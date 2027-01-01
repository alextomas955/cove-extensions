using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Paths;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Addressing;

/// <summary>
/// How one folder is spelled in Whisparr, or why it is not. <c>CoveRoot</c> is carried either way,
/// so a run can report one line per root, and is blank where the folder is under no library root.
/// </summary>
internal sealed record AddressedFolder(
    string? InstancePath,
    FolderAgreementRefusal? Refusal,
    string CoveRoot,
    IReadOnlyList<string> Tried)
{
    public bool Unanswered { get; init; }

    /// <summary>
    /// The library path the folder is in, as Whisparr spells it. Null where the folder has no path
    /// in Whisparr.
    /// </summary>
    public string? LibraryPath { get; init; }
}

internal sealed record FolderAddressRefusal(
    string CoveRoot, FolderAgreementRefusal Refusal, IReadOnlyList<string> Tried);

/// <summary>Turns a folder the library names into the path Whisparr can open.</summary>
/// <remarks>
/// One sample file and one set of probes per library root serve every folder under it, so the cost
/// grows with the roots and not with the folders.
/// <para>
/// A folder with no known path is refused, never guessed at. Whisparr answers an empty listing for
/// a path it cannot open, and the run would then report that there was nothing to do.
/// </para>
/// </remarks>
internal sealed class FolderAddressPort(
    SampleFilePort samples,
    LibraryRoots libraryRoots,
    ReportedRootPort instanceRoots,
    OptionsStore options,
    FolderAgreementCache cache)
{
    private static readonly FolderAgreementReading NotAsked =
        new(null, FolderAgreementRefusal.ProbeCouldNotBeRead, []) { Unanswered = true };

    private WhisparrSyncOptions? _stored;

    public async Task<AddressedFolder> AddressAsync(
        WhisparrInstance instance, string folder, CancellationToken ct)
    {
        // The most specific root. A tail below a shallower one can repeat folders a Whisparr root
        // already holds.
        if (PathText.MostSpecificRoot(folder, libraryRoots.Read()) is not { } coveRoot)
        {
            return new AddressedFolder(
                null, FolderAgreementRefusal.FolderUnderNoLibraryRoot, string.Empty, []);
        }

        var root = await AgreedRootAsync(instance, coveRoot, ct).ConfigureAwait(false);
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
    /// What <paramref name="coveRoot"/> comes to under <paramref name="supplied"/>, by the same
    /// probe a run uses, so a run never refuses a path that was accepted here.
    /// </summary>
    /// <remarks>
    /// A reading that resolved is held at once, so a saved mapping is in force on the next run. One
    /// that did not resolve is not held.
    /// </remarks>
    public async Task<AddressedFolder> ProbeSuppliedRootAsync(
        WhisparrInstance instance, string coveRoot, string supplied, CancellationToken ct)
    {
        var reading = await ReadAgreementAsync(instance, coveRoot, supplied, ct).ConfigureAwait(false);

        if (reading.InstanceRoot is not null)
        {
            // Held under the spelling the probe answered to, because the caller stores that one.
            cache.Hold(instance, coveRoot, reading.InstanceRoot, reading);
        }

        return Addressed(coveRoot, reading);
    }

    /// <summary>
    /// <see cref="AddressedFolder.InstancePath"/> carries Whisparr's own root, not a folder beneath
    /// it.
    /// </summary>
    public async Task<AddressedFolder> AgreedRootAsync(
        WhisparrInstance instance, string coveRoot, CancellationToken ct)
    {
        var stated = await StatedForAsync(coveRoot, ct).ConfigureAwait(false);

        return Addressed(
            coveRoot,
            cache.Held(instance, coveRoot, stated)
                ?? await EstablishAsync(instance, coveRoot, stated, ct).ConfigureAwait(false));
    }

    /// <summary>
    /// In the order given. Once a request gets no answer, Whisparr is asked nothing more, because
    /// each further root would wait out the same timeout. The roots left over read as not answered,
    /// and that is not held.
    /// </summary>
    public async Task<IReadOnlyList<AddressedFolder>> AgreedRootsAsync(
        WhisparrInstance instance, IReadOnlyList<string> coveRoots, CancellationToken ct)
    {
        var agreed = new List<AddressedFolder>(coveRoots.Count);
        var answers = true;
        foreach (var coveRoot in coveRoots)
        {
            var stated = await StatedForAsync(coveRoot, ct).ConfigureAwait(false);
            if (cache.Held(instance, coveRoot, stated) is not { } reading)
            {
                reading = answers
                    ? await EstablishAsync(instance, coveRoot, stated, ct).ConfigureAwait(false)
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

    // Read before the cache is asked, so that a reading held under a path the user has since
    // changed or removed is not used.
    private async Task<string?> StatedForAsync(string coveRoot, CancellationToken ct)
        => OutboundRefusalProjector.MappingFor(
            (await StoredAsync(ct).ConfigureAwait(false)).InstanceSettings.OutboundMappings,
            coveRoot);

    private async Task<FolderAgreementReading> EstablishAsync(
        WhisparrInstance instance, string coveRoot, string? stated, CancellationToken ct)
    {
        var reading = await ReadAgreementAsync(instance, coveRoot, stated, ct).ConfigureAwait(false);
        if (reading.Refusal is FolderAgreementRefusal.NoFileToProbeWith)
        {
            reading = cache.LastAgreed(instance, coveRoot, stated) ?? reading;
        }

        // Held whether it agreed or not, or a root Whisparr cannot see would be asked about once
        // per folder.
        cache.Hold(instance, coveRoot, stated, reading);
        return reading;
    }

    // A load deserialises the whole stored blob, so one run reads it once and not once per folder.
    private async Task<WhisparrSyncOptions> StoredAsync(CancellationToken ct)
        => _stored ??= await options.LoadAsync(ct).ConfigureAwait(false);

    private async Task<FolderAgreementReading> ReadAgreementAsync(
        WhisparrInstance instance, string coveRoot, string? mapping, CancellationToken ct)
    {
        var declared = await instanceRoots.ReadAsync(instance, ct).ConfigureAwait(false);
        var roots = libraryRoots.Read();
        var inside = FolderAgreement.InstanceRootsInside(
            coveRoot, roots, mapping, [.. (declared ?? []).Select(root => root.Path)]);
        var sample = await samples.ReadSampleFileAsync(coveRoot, inside, roots, ct).ConfigureAwait(false);
        if (sample is null)
        {
            return new FolderAgreementReading(
                null, FolderAgreementRefusal.NoFileToProbeWith, []);
        }

        // They are not used for the paths to try where the user entered one.
        if (declared is null && string.IsNullOrWhiteSpace(mapping))
        {
            return new FolderAgreementReading(
                null, FolderAgreementRefusal.ProbeCouldNotBeRead, []);
        }

        var candidates = FolderAgreement.CandidatesFor(
            sample.Path, coveRoot, [.. (declared ?? []).Select(root => root.Path)], mapping);
        if (candidates.Refusal is { } refused)
        {
            return new FolderAgreementReading(null, refused, candidates.Candidates);
        }

        var probed = new List<ProbedCandidate>(candidates.Candidates.Count);
        foreach (var candidate in candidates.Candidates)
        {
            var (found, unanswered) = await ProbeAsync(instance, candidate, ct).ConfigureAwait(false);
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

        // A file on neither disk says nothing about the path. Its drive can be away.
        var reading = FolderAgreement.Resolve(sample.Path, coveRoot, probed, sample.Size);
        return reading.Refusal is FolderAgreementRefusal.NothingResolved && !sample.IsOnDisk
            ? reading with { Refusal = FolderAgreementRefusal.NoFileOnDisk }
            : reading;
    }

    // Found is null where Whisparr could not be read.
    private static async Task<(ProbedPath? Found, bool Unanswered)> ProbeAsync(
        WhisparrInstance instance, string candidate, CancellationToken ct)
    {
        var listed = await instance
            .ReadInstanceFileAsync(FolderAgreement.AsTheInstanceSpells(candidate), ct)
            .ConfigureAwait(false);
        return (
            listed.Value is { } file ? new ProbedPath(file.IsThere, file.Size) : null,
            listed.NotAnswered);
    }
}
