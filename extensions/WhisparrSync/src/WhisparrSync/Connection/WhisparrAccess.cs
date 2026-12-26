using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Identity;
using WhisparrSync.Options;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

/// <summary>
/// What a verb needs before it can reach the connected instance: the stored settings, the stored
/// credential, and the source that binds a client to the pair.
/// </summary>
/// <remarks>
/// The three are always resolved together, so they travel as one service. The logger travels with them because a verb that cannot reach the instance reports it.
/// <para>
/// <see cref="Sources"/> answers which metadata source the bound instance identifies scenes by. A
/// verb that resolves an identity reads it once per operation, after it has a binding.
/// </para>
/// </remarks>
internal sealed record WhisparrAccess(
    OptionsStore Options,
    CredentialPort Credentials,
    WhisparrClientSource Instances,
    MetadataSourcePort Sources,
    SetupReadingHold Setup,
    ILogger Log)
{
    /// <summary>The access a background run resolves through.</summary>
    /// <remarks>
    /// Its <see cref="SourceAsync"/> reads the source even while the held setup reading says the
    /// instance is unreachable. A run can start seconds after a page took that reading, with the
    /// instance answering again, and a run that took the reading's word would end as failed having
    /// sent nothing. <paramref name="checkedAddress"/> is the address the run's own setup checks
    /// passed for, or null where it took none.
    /// </remarks>
    public static WhisparrAccess ForRun(IServiceProvider services, string? checkedAddress = null)
        => services.GetRequiredService<WhisparrAccess>() with
        {
            CheckedAddress = checkedAddress,
            ServesARun = true,
        };

    /// <summary>The metadata source the instance at <paramref name="binding"/> reads.</summary>
    /// <remarks>
    /// For a request, answers as not reached, and sends nothing, while the held setup reading says
    /// the instance at that address is unreachable. Every open page asks on load, and each request to
    /// an instance that is down waits out the transport bound and logs a warning. An access made by
    /// <see cref="ForRun"/> reads the source whatever the held reading says.
    /// </remarks>
    public Task<WhisparrAnswer<MetadataSource?>> SourceAsync(WhisparrBinding binding, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(binding);

        return !ServesARun && Setup.UnreachableAt(binding.BaseAddress.ToString())
            ? Task.FromResult(new WhisparrAnswer<MetadataSource?>(WhisparrOutcome.NoAnswer, null, null))
            : Sources.ReadAsync(Instances, binding, ct);
    }

    private bool ServesARun { get; init; }

    /// <summary>The address the setup checks passed for, or null where none were taken.</summary>
    /// <remarks>
    /// Resolving a target at any other address throws <see cref="ConnectionChangedException"/>, so
    /// a save made after the checks cannot send an action to an instance they never read. The
    /// setup gate sets it on the request's own instance before the handler runs.
    /// </remarks>
    public string? CheckedAddress { get; set; }
}
