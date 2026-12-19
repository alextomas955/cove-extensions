using Microsoft.Extensions.Logging;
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
    /// <summary>The metadata source the instance at <paramref name="binding"/> reads.</summary>
    /// <remarks>
    /// Answers as not reached, and sends nothing, while the held setup reading says the instance at
    /// that address is unreachable. Every open page asks on load, and each request to an instance
    /// that is down waits out the transport bound and logs a warning.
    /// </remarks>
    public Task<MetadataSourceReading> SourceAsync(WhisparrBinding binding, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(binding);

        return Setup.UnreachableAt(binding.BaseAddress.ToString())
            ? Task.FromResult(new MetadataSourceReading(null, Answered: false))
            : Sources.ReadAsync(Instances, binding, ct);
    }

    /// <summary>The address the setup checks passed for, or null where none were taken.</summary>
    /// <remarks>
    /// Resolving a target at any other address throws <see cref="ConnectionChangedException"/>, so
    /// a save made after the checks cannot send an action to an instance they never read. The
    /// setup gate sets it on the request's own instance before the handler runs.
    /// </remarks>
    public string? CheckedAddress { get; set; }
}
