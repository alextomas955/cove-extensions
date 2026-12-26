using WhisparrSync.Contracts;

namespace WhisparrSync.Monitoring;

/// <summary>One studio or performer, as the library holds it.</summary>
internal sealed record MonitoredEntity(WhisparrEntityKind Kind, int CoveId);
