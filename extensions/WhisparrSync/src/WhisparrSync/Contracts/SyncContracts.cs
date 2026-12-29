using System.Text.Json.Serialization;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum SyncRefusalKind
{
    None,

    NoInstanceConnected,

    /// <summary>A second run would offer the same scenes again.</summary>
    AlreadyRunning,
}

/// <param name="NotYetThere">How many identified scenes Whisparr does not hold.</param>
/// <param name="AlreadyThere">How many identified scenes it already holds.</param>
/// <param name="Skipped">
/// How many library entries carry no identifier Whisparr names entries by, so a run cannot add
/// them.
/// </param>
/// <param name="WithNoFileRecorded">
/// How many of <paramref name="AlreadyThere"/> Whisparr records no file against. A run still has
/// files to hand over for these.
/// </param>
/// <param name="Source">The metadata source the library's identifiers were read in.</param>
/// <param name="Endpoint">
/// The Remote ID endpoint of that source in Cove, so the page can list the videos that carry none.
/// </param>
public sealed record SyncPreviewView(
    int NotYetThere,
    int AlreadyThere,
    int Skipped,
    int WithNoFileRecorded,
    DateTimeOffset CountedAt,
    MetadataSource Source,
    string Endpoint);

/// <summary>How far a library sync, or a count of what one would do, has come.</summary>
/// <param name="ScenesFailed">Zero for a count, which changes nothing.</param>
/// <param name="ScenesPerStep">By how many scenes <paramref name="ScenesDone"/> moves at a time.</param>
/// <param name="SecondsLeft">Null for a count, and where Cove cannot estimate it.</param>
public sealed record SyncProgress(
    int ScenesDone, int ScenesTotal, int ScenesFailed, int ScenesPerStep, int? SecondsLeft)
{
    private static readonly TimeSpan EstimateSettlesAfter = TimeSpan.FromMinutes(2);

    // Null until the sync has declared its scenes. Its last unit is the linking and not a scene. That
    // one ends just before the sync does, so its failure is not told apart from a scene's.
    internal static SyncProgress? OfSync(JobInfo job, DateTimeOffset now)
    {
        if (job.UnitsTotal is not { } units || units < 2)
        {
            return null;
        }

        var total = units - 1;
        var done = job.UnitsCompleted ?? 0;

        // Cove estimates from the first few scenes on, and those say little about a long sync. A
        // short one can end before the time is up.
        var settled = now.UtcDateTime - job.StartedAt >= EstimateSettlesAfter || done >= total / 10d;
        return new SyncProgress(
            Math.Min(done, total),
            total,
            job.UnitsFailed ?? 0,
            ScenesPerStep: 1,
            settled && job.EtaSeconds is { } seconds ? (int)seconds : null);
    }
}

/// <summary>
/// <c>View</c> is null where no counts are in date. <c>LastSyncedAt</c> is null where no library
/// run has finished since Whisparr's address was saved. <c>LastSyncUnfinished</c> is true where Cove
/// stopped during the last run, until another run ends. <c>RecountFailed</c> is true where the
/// count a run takes when it ends could not finish, until a count or another run starts over it.
/// <c>CountFailed</c> is true where any other count was the last one and could not finish. The view
/// is then of the count before it.
/// <c>Progress</c> is of the sync while one runs, otherwise of the count. It is null where neither
/// runs, and until the one that runs knows how many scenes there are.
/// </summary>
public sealed record SyncPreviewRead(
    SyncPreviewView? View,
    SyncRefusalKind Refusal,
    bool SyncRunning,
    bool CountRunning,
    DateTimeOffset? LastSyncedAt,
    bool LastSyncUnfinished,
    bool RecountFailed,
    bool CountFailed,
    SyncProgress? Progress);

/// <summary>
/// <c>AlsoMonitor</c> is not stored, because a stored one would apply to a run started from
/// somewhere else. Absent reads as false.
/// </summary>
public sealed record SyncRunRequest(bool AlsoMonitor);

/// <summary>The job id is null on a refusal.</summary>
public sealed record SyncEnqueued(string? JobId, SyncRefusalKind Refusal);
