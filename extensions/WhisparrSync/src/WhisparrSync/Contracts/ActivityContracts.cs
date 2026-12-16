namespace WhisparrSync.Contracts;

/// <summary>What the dashboard widget states beside the setup reading.</summary>
/// <remarks>
/// <c>QueueCount</c> is the number the instance's own queue badge shows by default: every download it
/// holds, those it cannot match to a scene and pending releases included. It is null where no instance is connected or the instance
/// gave no readable answer, so an unread queue never reads as an empty one. <c>LastImportAtUtc</c> is
/// when the last import arrived through the import callback, and null when none has.
/// </remarks>
public sealed record WhisparrActivityView(int? QueueCount, DateTimeOffset? LastImportAtUtc);
