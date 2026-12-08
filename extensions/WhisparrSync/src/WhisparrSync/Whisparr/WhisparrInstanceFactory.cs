using Microsoft.Extensions.Logging;

namespace WhisparrSync.Whisparr;

/// <summary>Answers the outbound seam bound to one instance.</summary>
/// <remarks>
/// Obtained rather than held: the address and key are a stored setting read per request, so an
/// instance resolved at load time would predate the connection it describes.
/// </remarks>
public interface IWhisparrInstanceFactory
{
    /// <summary>The seam bound to <paramref name="binding"/>.</summary>
    IWhisparrClient Bound(WhisparrBinding binding);
}

// An instance is cheap, holding no connection and no buffer; the transport it sends through is the
// registered one.
internal sealed class WhisparrInstanceFactory(WhisparrTransport transport, ILogger<WhisparrInstanceFactory> log)
    : IWhisparrInstanceFactory
{
    public IWhisparrClient Bound(WhisparrBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        return new WhisparrInstance(binding, transport, log);
    }
}
