using Cove.Plugins;
using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Library;
using WhisparrSync.Linking;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Monitoring;

// Counts only. A member listing the identifiers would grow with the entity.
internal sealed record AddMyScenesRun(
    RunEnding Ending,
    int Registered,
    int AlreadyHeld,
    int Refused,
    int Excluded,
    int Unanswered)
{
    internal int Failed => Refused + Unanswered;

    // The library holds no scene to offer.
    internal bool NothingToRegister => Ending is RunEnding.Reached && Offered == 0;

    internal bool EverySceneFailed
        => Ending is RunEnding.Reached && Offered > 0 && Failed == Offered;

    private int Offered => Registered + AlreadyHeld + Excluded + Failed;
}

/// <summary>Adds every scene the library has of one studio or performer, and links their files.</summary>
// The scenes are added unmonitored, so the run links their files in the same job: an owned
// scene Whisparr holds with no file reads as missing. The scenes have no unit of their own, so one
// failed unit stands for all the work left undone.
internal sealed class AddMyScenesJob(
    SetupRecheck setup,
    WhisparrTargets targets,
    LibrarySceneIdentityPort library,
    AddMyScenesAimReader aims,
    LinkAiming aiming,
    EntityLinking linking,
    IExtensionServiceScopeFactory scopes)
{
    public const string JobId = "add-my-scenes";

    internal async Task RunAsync(MonitoredEntity entity, CoreJobProgress progress, CancellationToken ct)
    {
        var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
        if (refused is not null)
        {
            throw RunReport.NothingDone(SetupGate.NothingChangedSentence + " " + refused, progress);
        }

        if (await targets.ResolveForRunAsync(checkedAddress, ct).ConfigureAwait(false) is not { } target)
        {
            throw RunReport.NothingAdded(MonitorRefusalKind.NotConfigured, progress);
        }

        // The request that queued the run read the same values, so a refusal here is something that
        // changed since or a read that did not arrive. Failed rather than read as a library with no
        // scene to add.
        var read = await aims.ForRunAsync(entity, target, ct).ConfigureAwait(false);
        var aim = read.Value ?? throw RunReport.NothingAdded(read.Refusal, progress);

        var added = await AddAsync(entity, target, aim, ct).ConfigureAwait(false);
        var report = new RunReport(SummaryOf(added), added.Ending)
        {
            Unfinished = added.Failed > 0,
            NothingWorked = added.EverySceneFailed,
        };

        if (added.Ending is RunEnding.Reached && !added.NothingToRegister)
        {
            try
            {
                ct.ThrowIfCancellationRequested();
                report = await LinkAsync(entity, report, progress, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                progress.SetSummary(SummaryOf(added with { Ending = RunEnding.Cancelled }));
                throw;
            }
            catch (Exception failure)
                when (failure is InvalidOperationException or ConnectionChangedException)
            {
                progress.SetSummary(report.Summary + " " + failure.Message);
                throw;
            }
        }

        report.End(progress, ct);
    }

    // One bounded request for each scene. Each identifier is offered, counted and dropped, so nothing
    // grows with the entity. Whether a scene is already held is the instance's own answer per row,
    // never computed from a listing, so a second offer costs one request and changes nothing. The
    // catalogue refresh follows the loop because a registration becomes visible only once one has run;
    // it is issued even where every scene was held, and never on the cancelled path.
    //
    // A cancellation classifies the run as cancelled, never failed, and what was registered before it
    // stays registered.
    private async Task<AddMyScenesRun> AddAsync(
        MonitoredEntity entity, WhisparrTarget target, AddMyScenesAim aim, CancellationToken ct)
    {
        var registrar = new SceneRegistrar(target);
        var tally = new RegistrationTally();
        var offered = false;

        try
        {
            ct.ThrowIfCancellationRequested();
            await foreach (var foreignId in library.SceneIdentities(aim.Source, entity, ct).ConfigureAwait(false))
            {
                ct.ThrowIfCancellationRequested();
                target.Unanswered.ThrowIfStopped();
                offered = true;

                tally.Record((await registrar
                    .AddOwnedAsync(foreignId, aim.Defaults, folder: null, ct).ConfigureAwait(false)).Registration);
            }

            if (offered)
            {
                target.Counted(
                    await target.Instance.RefreshCatalogueAsync(entity.Kind, aim.EntityId, ct).ConfigureAwait(false));
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Ended(RunEnding.Cancelled);
        }
        catch (WhisparrStoppedAnsweringException)
        {
            return Ended(RunEnding.StoppedAnswering);
        }

        return Ended(RunEnding.Reached);

        AddMyScenesRun Ended(RunEnding ending)
            => new(
                ending,
                tally.Registered,
                tally.AlreadyHeld,
                tally.Refused,
                tally.Excluded,
                tally.Unanswered);
    }

    private async Task<RunReport> LinkAsync(
        MonitoredEntity entity, RunReport adding, CoreJobProgress progress, CancellationToken ct)
    {
        var (notReady, linkAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
        if (notReady is not null)
        {
            return adding with
            {
                Summary = adding.Summary + " " + LinkAiming.NothingLinked + " " + notReady,
                Unfinished = true,
            };
        }

        var linked = await linking.RunAsync(
                await aiming.AtAsync(linkAddress, LinkAiming.NothingLinked, ct).ConfigureAwait(false),
                entity,
                progress,
                ct)
            .ConfigureAwait(false);
        await OutboundRefusalProjector.RecordAsync(scopes, linked.AddressRefusals).ConfigureAwait(false);

        return adding with
        {
            Summary = adding.Summary + " " + LinkSummary.Of(linked),
            Ending = linked.Ending,
            Unfinished = adding.Unfinished || linked.LeftFilesUnlinked,
        };
    }

    // Counts, never a list of scenes: the sentence must not grow with the entity.
    private static string SummaryOf(AddMyScenesRun run)
        => run.NothingToRegister
            ? "Nothing was added. No video has an ID from the metadata source Whisparr uses."
            : SummaryCounts.Outcome(
                "added",
                CountedNoun.Scene,
                run.Registered,
                run.Ending,
                (run.AlreadyHeld, "already in Whisparr"),
                (run.Excluded, "excluded in Whisparr"),
                (run.Refused, SummaryCounts.RefusedByWhisparr),
                (run.Unanswered, SummaryCounts.NotConfirmed));
}
