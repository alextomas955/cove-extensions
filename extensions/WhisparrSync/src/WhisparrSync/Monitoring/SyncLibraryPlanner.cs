using System.Globalization;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.Missing;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

// The classification travels with the answer rather than being derived here: it is read off the
// add's own refusal.
//
// InstanceId is read off the answer the offer already has, so reaching the entry afterwards costs
// no further request. Held is the row the lookup answered for a scene the instance already holds,
// and null where the add's refusal said so instead.
internal sealed record SyncRegistration(
    SceneRegistration Registration,
    WhisparrResponse? Answer,
    int? InstanceId,
    SceneOnInstance? Held = null)
{
    // Why no add could be composed for a scene that was not added.
    internal Refusal WhyNotAdded { get; private init; }

    internal static SyncRegistration Offered(WhisparrResponse? answered)
        => new(
            AddAllMissingPlanner.Classify(answered),
            answered,
            MonitoringProjector.EntityIdIn(answered?.Body));

    // On the instance's exclusion list, so no add was sent.
    internal static SyncRegistration LeftOut { get; } = new(SceneRegistration.Excluded, null, null);

    internal static SyncRegistration NotAdded(Refusal why)
        => new(SceneRegistration.NotAdded, null, null) { WhyNotAdded = why };

    // The instance said it holds the scene before any add was sent.
    internal static SyncRegistration HeldAs(SceneOnInstance row)
        => new(SceneRegistration.AlreadyHeld, null, row.InstanceId, row);
}

// Counts only, so nothing here grows with the library. Refused is a scene the instance declined to
// flag or gave no answer about. LeftOut is a scene a person excluded, which is left unflagged on
// purpose and is no failure.
internal readonly record struct SceneMonitorTally(int Monitored, int Refused, int LeftOut = 0)
{
    internal static SceneMonitorTally Nothing => default;

    internal static SceneMonitorTally Excluded => new(0, 0, LeftOut: 1);

    // An answer nothing could be read out of counts as refused. Reporting a flag as set that was
    // not leaves a reader believing the instance is watching for a scene it is not.
    internal static SceneMonitorTally For(WhisparrResponse? answer)
        => answer?.Outcome() is MonitorRefusalKind.None
                ? new SceneMonitorTally(1, 0)
                : new SceneMonitorTally(0, 1);

    internal SceneMonitorTally Plus(SceneMonitorTally other)
        => new(Monitored + other.Monitored, Refused + other.Refused, LeftOut + other.LeftOut);
}

internal enum SyncLibraryRunOutcome
{
    Completed,

    NothingToRegister,

    // Stopped part way. What was registered before the stop stays registered.
    Cancelled,

    // Whisparr stopped answering part way, so the scenes after it were not offered.
    StoppedAnswering,
}

// Counts only; a member listing identifiers would grow with the library. Monitored, MonitorRefused
// and MonitorLeftOut count scenes, the rest count entries, and Moved is apart from Registered and
// AlreadyHeld because the run changed the instance without adding. WhyNotAdded is why the NotAdded
// scenes were sent nothing.
internal sealed record SyncLibraryRun(
    SyncLibraryRunOutcome Outcome,
    int Registered,
    int AlreadyHeld,
    int Refused,
    int Monitored,
    int MonitorRefused,
    int Offered,
    int Moved,
    int Excluded = 0,
    int Unanswered = 0,
    int MonitorLeftOut = 0,
    int NotAdded = 0,
    Refusal WhyNotAdded = default)
{
    internal bool EverySceneFailed
        => Outcome is SyncLibraryRunOutcome.Completed && Refused + Unanswered + NotAdded == Offered;
}

// What a run walks and what it does with each identifier.
//
// Identities is a factory because it is enumerated twice, to count and to offer, and both must come
// from one derivation: the stream applies the host's same-source rule in memory after the query's
// distinct, so a cheaper count would disagree with the number of ticks.
//
// Monitor is called for an entry already held as well as one just registered, the choice meaning
// monitor what I own. It takes the offer's own answer, so the instance's id costs no further
// request, and answers a tally because one entry can carry any number of scenes.
internal sealed record SyncLibrarySource(
    Func<CancellationToken, IAsyncEnumerable<LibrarySceneInFolder>> Identities,
    Func<LibrarySceneInFolder, string> Named,
    Func<LibrarySceneInFolder, CancellationToken, Task<SyncRegistration>> Register,
    Func<LibrarySceneInFolder, SyncRegistration, CancellationToken, Task<SceneMonitorTally>>? Monitor = null);

// The linking half, and which rows the walk offers at all. A pass that links nothing passes none of
// it.
//
// A folder is linked once the walk has left it, so the entries its files attach to are already
// registered. A row carrying nothing to register is a folder the walk placed no identifier under:
// it takes no unit and is counted in no tally, because a reader is being told about their scenes
// rather than about the shape of their directories.
internal sealed record SyncLibraryWalk(
    Func<LibrarySceneInFolder, bool>? Offers = null,
    Func<LibrarySceneInFolder, string?>? FolderOf = null,
    Func<string, CancellationToken, Task>? LinkFolder = null)
{
    internal bool Offered(LibrarySceneInFolder identity) => Offers is null || Offers(identity);
}

// Each identifier is offered, counted and dropped, so nothing grows with the library. Whether an
// entry is already held is the instance's own answer per row, never computed from a listing, so a
// second run creates no duplicate. A refusal never ends the run; every identifier is offered once
// and refusals are counted.
//
// The classification rides on SyncRegistration. The scene pass composes it through
// AddAllMissingPlanner.Classify, reused rather than restated: the error code is transcribed from
// what one instance answered, and a second transcription could drift while both files stayed green.
internal static class SyncLibraryPlanner
{
    // The host requires this order: count, declaration, units, summary last. A declaration after a
    // unit starts is refused, a run declaring none derives no fraction, and a summary set before
    // the last unit is overwritten by the host's aggregate line. Each unit is completed and
    // disposed in one scope: the host clears a unit's state only on disposal, so a run disposing
    // none leaves an entry per scene in a host dictionary.
    internal static async Task<SyncLibraryRun> RunAsync(
        SyncLibrarySource source,
        SyncLibraryWalk walk,
        IJobProgress progress,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(progress);
        ArgumentNullException.ThrowIfNull(walk);

        var monitors = source.Monitor is not null;
        var tally = new SyncLibraryTally();

        try
        {
            ct.ThrowIfCancellationRequested();

            var total = await CountAsync(source, walk, ct).ConfigureAwait(false);

            // Answered before anything is declared: the host returns immediately from its progress
            // refresh at a zero total, so a run declaring zero would derive no fraction and be
            // given no ending.
            if (total == 0)
            {
                return Ending(Nothing, monitors, progress);
            }

            progress.DeclareUnitCount(total);
            await OfferAsync(source, walk, total, tally, progress, ct)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Cancelled rather than failed: what was registered before the stop is in the instance's
            // catalogue and there is nothing to undo.
            return Ending(
                tally.Ended(SyncLibraryRunOutcome.Cancelled), monitors, progress);
        }
        catch (WhisparrStoppedAnsweringException)
        {
            return Ending(
                tally.Ended(SyncLibraryRunOutcome.StoppedAnswering), monitors, progress);
        }

        return Ending(
            tally.Ended(SyncLibraryRunOutcome.Completed), monitors, progress);
    }

    private static async Task<int> CountAsync(
        SyncLibrarySource source, SyncLibraryWalk walk, CancellationToken ct)
    {
        var total = 0;
        await foreach (var counting in source.Identities(ct).WithCancellation(ct).ConfigureAwait(false))
        {
            if (walk.Offered(counting))
            {
                total++;
            }
        }

        return total;
    }

    private static async Task OfferAsync(
        SyncLibrarySource source,
        SyncLibraryWalk walk,
        int total,
        SyncLibraryTally tally,
        IJobProgress progress,
        CancellationToken ct)
    {
        var folders = new FolderWalk(walk);

        await foreach (var identity in source.Identities(ct).WithCancellation(ct).ConfigureAwait(false))
        {
            ct.ThrowIfCancellationRequested();
            await folders.ArriveAsync(identity, ct).ConfigureAwait(false);

            if (!walk.Offered(identity))
            {
                continue;
            }

            tally.Offered++;
            var line = LineFor(tally.Offered, total);
            using var unit = progress.StartUnit(source.Named(identity), line);

            var answered = await source.Register(identity, ct).ConfigureAwait(false);
            tally.Record(answered);

            // Skipped where the offer was refused, left out, not made or not answered: no entry on the instance
            // is known there to set a flag on.
            if (source.Monitor is not null
                && answered.Registration
                    is not (SceneRegistration.Refused
                        or SceneRegistration.Unanswered
                        or SceneRegistration.NotAdded
                        or SceneRegistration.Excluded))
            {
                tally.RecordMonitoring(
                    await source.Monitor(identity, answered, ct).ConfigureAwait(false));
            }

            unit.Complete(OutcomeFor(answered.Registration), line);
        }

        await folders.LeaveAsync(ct).ConfigureAwait(false);
    }

    // The folder the walk is inside, linked as the walk leaves it and once more after the stream
    // ends so the last is not left out. A row naming no folder leaves the walk where it is: it is
    // an identifier the library holds no file for.
    private sealed class FolderWalk(SyncLibraryWalk walk)
    {
        private string? _inside;

        private bool Links => walk.FolderOf is not null && walk.LinkFolder is not null;

        internal async Task ArriveAsync(LibrarySceneInFolder identity, CancellationToken ct)
        {
            if (!Links || walk.FolderOf!(identity) is not { } arrived)
            {
                return;
            }

            if (_inside is not null && !string.Equals(_inside, arrived, StringComparison.Ordinal))
            {
                await walk.LinkFolder!(_inside, ct).ConfigureAwait(false);
            }

            _inside = arrived;
        }

        internal async Task LeaveAsync(CancellationToken ct)
        {
            if (_inside is not null && walk.LinkFolder is not null)
            {
                await walk.LinkFolder(_inside, ct).ConfigureAwait(false);
            }
        }
    }

    // The counters one run accumulates. Mutable and private to the run, so the offer loop states
    // what happened rather than carrying its locals through it.
    private sealed class SyncLibraryTally
    {
        private readonly RegistrationTally _counts = new();
        private SceneMonitorTally _monitoring = SceneMonitorTally.Nothing;
        private Refusal _whyNotAdded;

        internal int Offered { get; set; }

        internal void Record(SyncRegistration answered)
        {
            _counts.Record(answered.Registration);
            if (answered.Registration is SceneRegistration.NotAdded)
            {
                _whyNotAdded = answered.WhyNotAdded;
            }
        }

        internal void RecordMonitoring(SceneMonitorTally marked)
            => _monitoring = _monitoring.Plus(marked);

        internal SyncLibraryRun Ended(SyncLibraryRunOutcome outcome)
            => new(
                outcome,
                _counts.Registered,
                _counts.AlreadyHeld,
                _counts.Refused,
                _monitoring.Monitored,
                _monitoring.Refused,
                Offered,
                _counts.Moved,
                _counts.Excluded,
                _counts.Unanswered,
                _monitoring.LeftOut,
                _counts.NotAdded,
                _whyNotAdded);
    }

    // Composed under the invariant culture with a grouped format, so one figure reads the same
    // everywhere, including beside the browser's own grouping. No word for a batch, chunk, unit or
    // slice appears here or in the summary: a reader could take any for a number of entries.
    internal static string LineFor(int offered, int total)
        => string.Create(CultureInfo.InvariantCulture, $"Scene {offered:N0} of {total:N0}");

    // Counts, not a list of scenes. Added, already in Whisparr, moved and failed are stated apart as
    // different facts. Monitoring is named only where it was asked for, so a run with the choice
    // off says nothing about a flag it never set.
    internal static string SummaryOf(SyncLibraryRun run, bool monitoring)
    {
        ArgumentNullException.ThrowIfNull(run);

        if (run.Outcome == SyncLibraryRunOutcome.NothingToRegister)
        {
            return "Nothing was added. No video in your library has an ID from the metadata source "
                + "Whisparr uses.";
        }

        var ending = run.Outcome switch
        {
            SyncLibraryRunOutcome.Cancelled => ", then stopped",
            SyncLibraryRunOutcome.StoppedAnswering => ", then Whisparr stopped answering",
            _ => string.Empty,
        };

        return SummaryCounts.Figures(
                (run.Registered, $"{SummaryCounts.Scenes(run.Registered)} added"),
                (run.AlreadyHeld, "already in Whisparr"),
                (run.Moved, "moved to the root holding their files"),
                (run.Excluded, "excluded in Whisparr"),
                (run.Refused, "failed"),
                (run.Unanswered, SummaryCounts.NoAnswer),
                (run.NotAdded, "not added to Whisparr"))
            + Monitoring(run, monitoring) + ending + "."
            + (run.NotAdded > 0 ? " " + RunRefusal.SentenceFor(run.WhyNotAdded) : string.Empty);
    }

    internal static SyncLibraryRun Nothing { get; } =
        new(SyncLibraryRunOutcome.NothingToRegister, 0, 0, 0, 0, 0, 0, 0);

    private static SyncLibraryRun Ending(
        SyncLibraryRun run, bool monitoring, IJobProgress progress)
    {
        progress.SetSummary(SummaryOf(run, monitoring));
        return run;
    }

    // The noun is left implicit, every other figure already being in scenes. The could-not figure
    // is every scene that was not flagged, a reader being told how many are unwatched.
    private static string Monitoring(SyncLibraryRun run, bool monitoring)
    {
        if (!monitoring)
        {
            return string.Empty;
        }

        var unflagged = run.MonitorRefused + run.MonitorLeftOut;
        var couldNot = unflagged == 0
            ? string.Empty
            : string.Create(
                CultureInfo.InvariantCulture, $", {unflagged:N0} not monitored");

        return string.Create(
            CultureInfo.InvariantCulture, $", {run.Monitored:N0} monitored{couldNot}");
    }

    // A scene the instance already held is skipped rather than succeeded: nothing changed, and the
    // host's aggregate counts the two apart. An entry this run moved succeeded, because the run did
    // change the instance.
    internal static JobUnitOutcome OutcomeFor(SceneRegistration registration) => registration switch
    {
        SceneRegistration.Registered => JobUnitOutcome.Succeeded,
        SceneRegistration.Moved => JobUnitOutcome.Succeeded,
        SceneRegistration.AlreadyHeld
            or SceneRegistration.Excluded
            or SceneRegistration.NotHeld => JobUnitOutcome.Skipped,
        _ => JobUnitOutcome.Failed,
    };
}
