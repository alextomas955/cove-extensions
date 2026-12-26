using WhisparrSync.Contracts;

namespace WhisparrSync.Missing;

/// <summary>Which catalogue one whole-entity marking run is about, and which way it marks.</summary>
/// <remarks>Carries the narrowing, never the scenes, so the run does not grow with the catalogue.</remarks>
internal sealed record MissingMonitorAllBatch(
    WhisparrEntityKind Kind,
    int CoveId,
    string? TitleSearch,
    string? Filters,
    MissingBulkVerb Verb = MissingBulkVerb.Monitor);

/// <summary>The whole-catalogue marking job's id.</summary>
/// <remarks>
/// The set is derived once when the run starts, from the instance's catalogue the derivation
/// already holds.
/// </remarks>
internal static class MissingMonitorAllJob
{
    public const string JobId = "missing-monitor-all";
}
