using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

/// <summary>A studio or performer the instance holds, and the id the instance gives it.</summary>
internal sealed record HeldEntity(int EntityId, EntityOnInstance State);
