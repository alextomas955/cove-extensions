namespace WhisparrSync.Whisparr;

/// <summary>Answers the outbound seam bound to one instance.</summary>
/// <remarks>
/// Obtained rather than held: the address and key are a stored setting read per request, so an
/// instance resolved at load time would predate the connection it describes. An instance is cheap,
/// holding no connection and no buffer; the transport it sends through is the registered one.
/// </remarks>
internal delegate IWhisparrClient WhisparrClientSource(WhisparrBinding binding);
