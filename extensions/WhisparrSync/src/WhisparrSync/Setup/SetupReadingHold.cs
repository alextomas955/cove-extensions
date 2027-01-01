using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Renaming;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Setup;

/// <summary>The last setup reading, held for a minute so the requests that follow it reuse
/// it.</summary>
/// <remarks>
/// A reading is served only for the address it was taken at, and only while Cove has the library
/// paths, the metadata servers and the Renamer state it was taken with. Every writer of another
/// setting a check reads must drop it. A reading in flight while one was dropped is answered to its
/// caller and not held, because it may describe the settings from before the drop.
/// <para>
/// A reading that found Whisparr unreachable is held for a shorter time, because Whisparr coming
/// back writes no setting and so drops nothing.
/// </para>
/// </remarks>
internal sealed class SetupReadingHold(
    IExtensionServiceScopeFactory scopes, CoveConfiguration cove, RenamerPresence renamer, TimeProvider clock)
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    internal static readonly TimeSpan UnreachableLifetime = TimeSpan.FromSeconds(10);

    private Held? _held;
    private int _generation;

    /// <summary>
    /// The held reading for the stored address, or a fresh one where none is held.
    /// </summary>
    public Task<SetupReading> ReadAsync(CancellationToken ct)
        => ReadingAsync(fresh: false, readAgainSpent: false, ct);

    /// <summary>A fresh reading, which replaces the held one.</summary>
    public Task<SetupReading> FreshAsync(CancellationToken ct)
    {
        Drop();
        return ReadingAsync(fresh: true, readAgainSpent: false, ct);
    }

    /// <summary>
    /// A fresh reading where the held one found Whisparr unreachable, otherwise as <see
    /// cref="ReadAsync"/>. For a user who has started Whisparr again.
    /// </summary>
    /// <remarks>
    /// Any caller can use this, so it replaces a held reading at most once, and the reading it
    /// takes is not replaced by another read again. The held reading stays while the new one is
    /// taken, so a concurrent caller sends no request of its own.
    /// </remarks>
    public Task<SetupReading> ReadAgainAsync(CancellationToken ct)
    {
        var held = Volatile.Read(ref _held);
        var claimed = held is { ReadAgainSpent: false }
            && IsLive(held)
            && UnreachableIn(held.Reading.View)
            && Interlocked.CompareExchange(ref _held, held with { ReadAgainSpent = true }, held) == held;
        return claimed
            ? ReadingAsync(fresh: true, readAgainSpent: true, ct)
            : ReadAsync(ct);
    }

    /// <summary>
    /// Whether the held reading of <paramref name="address"/> says Whisparr was unreachable. Takes
    /// no reading: false where no live one of that address is held.
    /// </summary>
    public bool UnreachableAt(string address) => LiveAt(address) is { } view && UnreachableIn(view);

    /// <summary>
    /// Whether the held reading of <paramref name="address"/> says Whisparr is too old. Takes no
    /// reading: null where no live one of that address is held.
    /// </summary>
    public bool? TooOldAt(string address)
        => LiveAt(address) is { } view ? FailedIn(view, SetupFailureReason.VersionTooOld) : null;

    /// <summary>
    /// Whether the held reading says the setup is not ready. Takes no reading: false where no live
    /// one is held.
    /// </summary>
    public bool HeldNotReady
        => Volatile.Read(ref _held) is { } held && IsLive(held) && !held.Reading.View.Ready;

    public void Drop()
    {
        Interlocked.Increment(ref _generation);
        Volatile.Write(ref _held, null);
    }

    private Task<SetupReading> ReadingAsync(bool fresh, bool readAgainSpent, CancellationToken ct)
        => RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            // Read before the connection: a reading of a connection that a save has replaced since
            // is not held.
            var generation = Volatile.Read(ref _generation);
            var checkedInCove = CheckedInCove();
            var stored = await services.GetRequiredService<CredentialPort>()
                .ResolveAsync(ct)
                .ConfigureAwait(false);
            if (!fresh
                && Volatile.Read(ref _held) is { } held
                && IsLive(held)
                && WhisparrBinding.IsSameAddress(held.Reading.Address, stored.Address?.ToString()))
            {
                return held.Reading;
            }

            var reading = await services.GetRequiredService<SetupCheck>()
                .RunAsync(stored, renamer.IsActive(), ct)
                .ConfigureAwait(false);
            if (generation == Volatile.Read(ref _generation))
            {
                Volatile.Write(ref _held, new Held(reading, checkedInCove, clock.GetUtcNow(), readAgainSpent));
            }

            return reading;
        });

    private bool IsLive(Held held)
        => clock.GetUtcNow() - held.At
                < (UnreachableIn(held.Reading.View) ? UnreachableLifetime : Lifetime)
            && held.CheckedInCove.SequenceEqual(CheckedInCove());

    // What the checks read of Cove itself, which Cove changes without telling this extension.
    private List<string> CheckedInCove()
        => [
            $"{renamer.IsActive()}",
            .. cove.CovePaths.Select(path => path.Path),
            .. cove.Scraping.MetadataServers.Select(
                server => $"{server.Endpoint} {string.IsNullOrWhiteSpace(server.ApiKey)}"),
        ];

    // A rejected key, or an address that is not Whisparr, is an answer, and only a saved setting
    // changes it.
    internal static bool UnreachableIn(SetupCheckView view)
        => FailedIn(view, SetupFailureReason.Unreachable);

    private static bool FailedIn(SetupCheckView view, SetupFailureReason connection)
        => view.Items.Any(item => item.Kind is SetupCheckKind.Connection
            && item.State is SetupCheckState.Failed
            && item.Reason == connection);

    private SetupCheckView? LiveAt(string address)
        => Volatile.Read(ref _held) is { } held
            && IsLive(held)
            && WhisparrBinding.IsSameAddress(held.Reading.Address, address)
                ? held.Reading.View
                : null;

    // ReadAgainSpent: a read again has replaced this reading, is replacing it, or took it.
    private sealed record Held(
        SetupReading Reading, IReadOnlyList<string> CheckedInCove, DateTimeOffset At, bool ReadAgainSpent);
}
