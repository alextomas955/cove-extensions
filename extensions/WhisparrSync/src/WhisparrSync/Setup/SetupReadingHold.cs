using Cove.Extensions.Shared;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;

namespace WhisparrSync.Setup;

/// <summary>Takes one fresh setup reading through the services of a scope elevated to System.</summary>
internal delegate Task<SetupReading> SetupChecking(IServiceProvider services, CancellationToken ct);

/// <summary>The last setup reading, held for a minute so the requests that follow it reuse it.</summary>
/// <remarks>
/// A singleton holding one reading. A reading is served only for the address it was taken at, so a
/// saved address misses it rather than waiting out its lifetime. Every writer of a setting a check
/// reads drops it. A reading that was in flight while one was dropped is answered to its caller and
/// not held, because it may describe the settings from before the drop.
/// <para>
/// A reading whose connection check found the instance unreachable is held for a shorter time. The
/// instance coming back writes no setting, so nothing drops that reading, and every open page reads
/// it until it expires.
/// </para>
/// </remarks>
internal sealed class SetupReadingHold(SetupChecking check, TimeProvider clock)
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    internal static readonly TimeSpan UnreachableLifetime = TimeSpan.FromSeconds(10);

    private Held? _held;
    private int _generation;

    /// <summary>The held reading for the stored address, or a fresh one where none is held.</summary>
    public Task<SetupReading> ReadAsync(IServiceScopeFactory scopes, CancellationToken ct)
        => ReadingAsync(scopes, fresh: false, ct);

    /// <summary>A fresh reading, which replaces the held one.</summary>
    public Task<SetupReading> FreshAsync(IServiceScopeFactory scopes, CancellationToken ct)
    {
        Drop();
        return ReadingAsync(scopes, fresh: true, ct);
    }

    /// <summary>
    /// A fresh reading where the held one found the instance unreachable, otherwise as
    /// <see cref="ReadAsync"/>.
    /// </summary>
    /// <remarks>
    /// For a reader who has started the instance again: nothing else replaces that reading before it
    /// expires, and while it is held every request reads the instance as not reached.
    /// <para>
    /// Any reader can call this, so it replaces a held reading at most once, and the reading it takes
    /// is not replaced by another read again. The first caller claims the held reading, which stays
    /// held while the new one is taken: a concurrent caller is answered from it, and every other read
    /// still finds the instance unreachable rather than sending a request of its own.
    /// </para>
    /// </remarks>
    public Task<SetupReading> ReadAgainAsync(IServiceScopeFactory scopes, CancellationToken ct)
    {
        var held = Volatile.Read(ref _held);
        var claimed = held is { ReadAgainSpent: false }
            && IsLive(held)
            && UnreachableIn(held.Reading.View)
            && Interlocked.CompareExchange(ref _held, held with { ReadAgainSpent = true }, held) == held;
        return claimed
            ? ReadingAsync(scopes, fresh: true, ct, readAgainSpent: true)
            : ReadAsync(scopes, ct);
    }

    /// <summary>
    /// Whether the held reading of <paramref name="address"/> says the instance was unreachable.
    /// </summary>
    /// <remarks>Takes no reading and sends nothing: false where no live reading of that address is held.</remarks>
    public bool UnreachableAt(string address)
        => Volatile.Read(ref _held) is { } held
            && IsLive(held)
            && ConnectionTester.IsSameAddress(held.Reading.Address, address)
            && UnreachableIn(held.Reading.View);

    /// <summary>Whether the held reading says the setup is not ready.</summary>
    /// <remarks>
    /// Takes no reading and sends nothing: false where no live reading is held. Every save of a
    /// setting a check reads drops the held reading, so a held one describes the stored settings.
    /// </remarks>
    public bool HeldNotReady
        => Volatile.Read(ref _held) is { } held && IsLive(held) && !held.Reading.View.Ready;

    public void Drop()
    {
        Interlocked.Increment(ref _generation);
        Volatile.Write(ref _held, null);
    }

    private Task<SetupReading> ReadingAsync(
        IServiceScopeFactory scopes, bool fresh, CancellationToken ct, bool readAgainSpent = false)
        => RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            if (!fresh && Volatile.Read(ref _held) is { } held && IsLive(held))
            {
                var stored = await OutboundPair
                    .ResolveAsync(services.GetRequiredService<CredentialPort>(), ct)
                    .ConfigureAwait(false);
                if (ConnectionTester.IsSameAddress(
                        held.Reading.Address, stored.Address?.ToString()))
                {
                    return held.Reading;
                }
            }

            var generation = Volatile.Read(ref _generation);
            var reading = await check(services, ct).ConfigureAwait(false);
            if (generation == Volatile.Read(ref _generation))
            {
                Volatile.Write(ref _held, new Held(reading, clock.GetUtcNow(), readAgainSpent));
            }

            return reading;
        });

    private bool IsLive(Held held)
        => clock.GetUtcNow() - held.At
            < (UnreachableIn(held.Reading.View) ? UnreachableLifetime : Lifetime);

    // A rejected key or an address that is not Whisparr is an instance that answered, which only a
    // saved setting changes, and every save drops the reading.
    internal static bool UnreachableIn(SetupCheckView view)
        => view.Items.Any(item => item.Kind is SetupCheckKind.Connection
            && item.State is SetupCheckState.Failed
            && item.Reason is SetupFailureReason.Unreachable);

    // ReadAgainSpent: a read again has replaced this reading, is replacing it, or took it.
    private sealed record Held(SetupReading Reading, DateTimeOffset At, bool ReadAgainSpent);
}
