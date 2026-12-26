using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Addressing;

/// <summary>Which instance a folder is being addressed on, and how to ask it.</summary>
internal sealed record FolderAddressTarget(
    WhisparrBinding Binding,
    WhisparrInstance Filesystem);

/// <summary>How one folder is spelled on the connected instance, or why it is not.</summary>
/// <remarks>
/// Exactly one of InstancePath and Refusal is non-null. CoveRoot is blank where the folder sits
/// under no library root, and is carried either way so a run can report one line per root.
/// </remarks>
public sealed record AddressedFolder(
    string? InstancePath,
    FolderAgreementRefusal? Refusal,
    string CoveRoot,
    IReadOnlyList<string> Tried)
{
    /// <inheritdoc cref="FolderAgreementReading.Unanswered"/>
    public bool Unanswered { get; init; }

    /// <summary>
    /// The library path the folder is in, as the instance spells it. Null where the folder has no
    /// path on the instance.
    /// </summary>
    public string? LibraryPath { get; init; }
}

// One line per library root, named once however many folders sit under it.
internal sealed record FolderAddressRefusal(
    string CoveRoot, FolderAgreementRefusal Refusal, IReadOnlyList<string> Tried);

// A singleton, bounded by construction: one entry per instance address and configured library root,
// both operator-created. Nothing per folder, file or entity joins it.
//
// An entry is good only for what it was established from: the instance it was read off and the
// stored path, if any, it was read under. A change to either misses the entry instead of waiting
// out its expiry, so a withdrawn or changed path is out of use on the next run. Everything else
// the reading depends on expires rather than being noticed, because a root added or remounted in
// Whisparr is a change this extension is never told about. A setup reading forgets the instance's
// refusals, because the person asking may just have fixed a root. It keeps the agreements: one
// can rest on a file that has since left the library path, and nothing could establish it again.
internal sealed class FolderAgreementCache(TimeProvider clock)
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    // Shorter than Lifetime: a refusal says only that asking is not currently worth doing, and a
    // mount that came back has to be noticed within a run or two. It still outlives one run's
    // folder loop, so a run over thousands of folders cannot re-probe per folder.
    internal static readonly TimeSpan RefusedLifetime = TimeSpan.FromMinutes(2);

    private readonly ConcurrentDictionary<
        (string Instance, string CoveRoot),
        (DateTimeOffset ReadAt, TimeSpan For, string? Stated, FolderAgreementReading Reading)>
        _entries = new();

    internal FolderAgreementReading? Held(
        FolderAddressTarget target, string coveRoot, string? stated)
        => _entries.TryGetValue(KeyFor(target, coveRoot), out var entry)
            && clock.GetUtcNow() - entry.ReadAt < entry.For
            && string.Equals(entry.Stated, stated, StringComparison.Ordinal)
                ? entry.Reading
                : null;

    internal void Hold(
        FolderAddressTarget target,
        string coveRoot,
        string? stated,
        FolderAgreementReading reading)
        => _entries[KeyFor(target, coveRoot)] = (
            clock.GetUtcNow(),
            reading.Refusal is null ? Lifetime : RefusedLifetime,
            stated,
            reading);

    internal void ForgetRefusals(string instance)
    {
        foreach (var (key, entry) in _entries)
        {
            if (entry.Reading.Refusal is not null
                && string.Equals(key.Instance, instance, StringComparison.Ordinal))
            {
                _entries.TryRemove(key, out _);
            }
        }
    }

    // Keyed on the instance the reading came from, because what it holds is that instance's own
    // root, and on the Cove root it was read for.
    private static (string Instance, string CoveRoot) KeyFor(
        FolderAddressTarget target, string coveRoot)
        => (target.Binding.Instance, coveRoot);
}

/// <summary>Turns a folder the library names into the path the instance can open.</summary>
/// <remarks>
/// One sample file and one set of probes per library root, reused by every folder under it, so a
/// run's cost grows with the root count and not with the folder count.
/// <para>
/// A folder that cannot be addressed is refused, never guessed at. An instance handed the library's
/// own spelling answers an empty listing, and the run then reports a clean zero.
/// </para>
/// </remarks>
internal sealed class FolderAddressPort(
    ISampleFilePort samples,
    ICoveLibraryPort library,
    ReportedRootPort instanceRoots,
    OptionsStore options,
    FolderAgreementCache cache,
    ILogger<FolderAddressPort> log)
{
    private static readonly FolderAgreementReading NotAsked =
        new(null, FolderAgreementRefusal.ProbeCouldNotBeRead, []) { Unanswered = true };

    private WhisparrSyncOptions? _stored;

    /// <summary><paramref name="folder"/> as <paramref name="target"/> spells it.</summary>
    /// <exception cref="ArgumentException"><paramref name="folder"/> is blank.</exception>
    public async Task<AddressedFolder> AddressAsync(
        FolderAddressTarget target, string folder, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);

        // The most specific root: the tail is taken below it, so a shallower one gives a tail
        // carrying segments an instance root already holds, and the rebuilt candidate then names a
        // path neither system has.
        if (PathCandidateGuard.MostSpecificRoot(folder, library.ReadLibraryRoots()) is not { } coveRoot)
        {
            return new AddressedFolder(
                null, FolderAgreementRefusal.FolderUnderNoLibraryRoot, string.Empty, []);
        }

        var root = await AgreedRootAsync(target, coveRoot, ct).ConfigureAwait(false);
        if (root.InstancePath is not { } agreed)
        {
            return root;
        }

        return FolderAgreement.Address(folder, coveRoot, agreed) is { } addressed
            ? root with { InstancePath = addressed, LibraryPath = agreed }
            : root with
            {
                InstancePath = null,
                Refusal = FolderAgreementRefusal.FolderUnderNoLibraryRoot,
            };
    }

    /// <summary>
    /// What <paramref name="coveRoot"/> itself comes to under <paramref name="supplied"/>, asking the
    /// instance rather than anything stored.
    /// </summary>
    /// <remarks>
    /// The same probe and verdict a run takes, so a path accepted here cannot be one a run then
    /// refuses. A reading that resolved is held for <paramref name="coveRoot"/> at once, so a saved
    /// mapping is in force on the next run rather than after the previous reading expires. One that
    /// did not resolve is not held.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// <paramref name="coveRoot"/> or <paramref name="supplied"/> is blank.
    /// </exception>
    public async Task<AddressedFolder> ProbeSuppliedRootAsync(
        FolderAddressTarget target, string coveRoot, string supplied, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrWhiteSpace(coveRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(supplied);

        var reading = await ReadAgreementAsync(target, coveRoot, supplied, ct).ConfigureAwait(false);

        if (reading.InstanceRoot is not null)
        {
            // Held under the spelling the probe answered to, not the one that was typed: that is
            // what the caller stores and what the next run reads.
            cache.Hold(target, coveRoot, reading.InstanceRoot, reading);
        }

        return Addressed(coveRoot, reading);
    }

    /// <summary>
    /// What instance root <paramref name="coveRoot"/> itself agrees with on
    /// <paramref name="target"/>.
    /// </summary>
    /// <remarks>
    /// Uses the same held reading every folder under that root is addressed through.
    /// <see cref="AddressedFolder.InstancePath"/> carries the instance's own root, not a folder
    /// beneath it.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="coveRoot"/> is blank.</exception>
    public async Task<AddressedFolder> AgreedRootAsync(
        FolderAddressTarget target, string coveRoot, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrWhiteSpace(coveRoot);

        var stated = await StatedForAsync(coveRoot, ct).ConfigureAwait(false);

        return Addressed(
            coveRoot,
            cache.Held(target, coveRoot, stated)
                ?? await EstablishAsync(target, coveRoot, stated, ct).ConfigureAwait(false));
    }

    /// <summary>What each of <paramref name="coveRoots"/> agrees with, in the same order.</summary>
    /// <remarks>
    /// Once a request gets no answer, the instance is asked nothing more: each further root would
    /// wait out the same timeout. The roots left over read as not answered, and that is not held, so
    /// the next reader asks about them.
    /// </remarks>
    public async Task<IReadOnlyList<AddressedFolder>> AgreedRootsAsync(
        FolderAddressTarget target, IReadOnlyList<string> coveRoots, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(coveRoots);

        var agreed = new List<AddressedFolder>(coveRoots.Count);
        var answers = true;
        foreach (var coveRoot in coveRoots)
        {
            var stated = await StatedForAsync(coveRoot, ct).ConfigureAwait(false);
            if (cache.Held(target, coveRoot, stated) is not { } reading)
            {
                reading = answers
                    ? await EstablishAsync(target, coveRoot, stated, ct).ConfigureAwait(false)
                    : NotAsked;
                answers = !reading.Unanswered;
            }

            agreed.Add(Addressed(coveRoot, reading));
        }

        return agreed;
    }

    private static AddressedFolder Addressed(string coveRoot, FolderAgreementReading reading)
        => new(reading.InstanceRoot, reading.Refusal, coveRoot, reading.Tried)
        {
            Unanswered = reading.Unanswered,
        };

    // Read before the cache is asked, not inside the establishing path: a held reading taken under a
    // path that has since been withdrawn or changed must lose to the store.
    private async Task<string?> StatedForAsync(string coveRoot, CancellationToken ct)
        => OutboundRefusalProjector.MappingFor(
            (await StoredAsync(ct).ConfigureAwait(false)).InstanceSettings.OutboundMappings,
            coveRoot);

    private async Task<FolderAgreementReading> EstablishAsync(
        FolderAddressTarget target, string coveRoot, string? stated, CancellationToken ct)
    {
        var reading = await ReadAgreementAsync(target, coveRoot, stated, ct).ConfigureAwait(false);

        // Held whether it agreed or not, so a root the instance cannot see is asked about at the
        // refusal rate rather than once per folder under it.
        cache.Hold(target, coveRoot, stated, reading);
        return reading;
    }

    // A load reads and deserialises the host store's blob every time. The port is scoped and a
    // run's folder loop is one sequential pass through one instance, so memoising costs one read
    // per run rather than one per folder.
    private async Task<WhisparrSyncOptions> StoredAsync(CancellationToken ct)
        => _stored ??= await options.LoadAsync(ct).ConfigureAwait(false);

    // Under a supplied mapping the instance's declared roots are not read: that outbound request
    // has no part in a root an operator has settled.
    private async Task<FolderAgreementReading> ReadAgreementAsync(
        FolderAddressTarget target, string coveRoot, string? mapping, CancellationToken ct)
    {
        var sample = await samples.ReadSampleFileAsync(coveRoot, ct).ConfigureAwait(false);
        if (sample is null)
        {
            return new FolderAgreementReading(
                null, FolderAgreementRefusal.NoFileToProbeWith, []);
        }

        var declared = string.IsNullOrWhiteSpace(mapping)
            ? await instanceRoots.ReadAsync(ct).ConfigureAwait(false)
            : [];
        if (declared is null)
        {
            return new FolderAgreementReading(
                null, FolderAgreementRefusal.ProbeCouldNotBeRead, []);
        }

        var candidates = FolderAgreement.CandidatesFor(sample.Path, coveRoot, declared, mapping);
        if (candidates.Refusal is { } refused)
        {
            return new FolderAgreementReading(null, refused, candidates.Candidates);
        }

        var probed = new List<ProbedCandidate>(candidates.Candidates.Count);
        foreach (var candidate in candidates.Candidates)
        {
            var (found, unanswered) = await ProbeAsync(target, candidate, ct).ConfigureAwait(false);
            if (found is null)
            {
                return new FolderAgreementReading(
                    null, FolderAgreementRefusal.ProbeCouldNotBeRead, candidates.Candidates)
                {
                    Unanswered = unanswered,
                };
            }

            probed.Add(new ProbedCandidate(candidate, found));
        }

        return FolderAgreement.Resolve(sample.Path, coveRoot, probed, sample.Size);
    }

    // Found is null where the instance could not be read. The instance answers an empty listing for
    // a path it cannot open rather than failing, which makes the question a definite yes or no.
    private async Task<(ProbedPath? Found, bool Unanswered)> ProbeAsync(
        FolderAddressTarget target, string candidate, CancellationToken ct)
    {
        var separator = candidate.LastIndexOf('/');
        if (separator < 1)
        {
            return (null, false);
        }

        WhisparrResponse answer;
        try
        {
            answer = await target.Filesystem
                .ReadInstanceFolderAsync(
                    FolderAgreement.AsTheInstanceSpells(candidate[..separator]), ct)
                .ConfigureAwait(false);
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            WhisparrSyncLog.FolderProbeFailed(log, target.Binding.BaseAddress.Host);
            return (null, true);
        }

        return (FileIn(answer.Body, candidate), WhisparrResponse.NotAnswered(answer));
    }

    // Returns null where the body is not a listing: an answer past the client's read bound, an
    // unreadable body and another shape all establish nothing. A listing that names no such file
    // is an answer, and reads as no file there.
    private static ProbedPath? FileIn(string body, string candidate)
    {
        if (WhisparrPayloadReader.ObjectIn(body) is not { } listing
            || listing["files"] is not JsonArray files)
        {
            return null;
        }

        foreach (var file in files.OfType<JsonObject>())
        {
            if ((file["path"] as JsonValue)?.GetValue<string>() is not { } path
                || !string.Equals(
                    PathCandidateGuard.Normalize(path),
                    PathCandidateGuard.Normalize(candidate),
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            return new ProbedPath(
                true,
                (file["size"] as JsonValue)?.TryGetValue<long>(out var size) == true ? size : null);
        }

        return new ProbedPath(false, null);
    }
}
