using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Paths;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Linking;

internal sealed record LinkTarget(
    WhisparrTarget Whisparr, MetadataSource Source, IReadOnlyList<string> CoveRoots);

/// <summary><c>InstanceRoots</c> is read once, when the pass starts.</summary>
internal sealed record LinkPass(
    LinkTarget Target, IReadOnlyList<OfferedRootFolder> InstanceRoots, LinkTally Tally)
{
    internal WhisparrTarget Whisparr => Target.Whisparr;

    /// <summary>The video whose old scenes give up its file in this pass, before the new one gets it.</summary>
    internal int? MovedVideo { get; init; }

    /// <summary>
    /// What an add of a scene that Whisparr does not have names. Null for a run that leaves such a scene out.
    /// </summary>
    internal AddDefaults? Adding { get; init; }

    internal FolderReads Reads { get; } = new();

    /// <summary>Null for the link of one scene, which never waits long.</summary>
    internal IJobProgress? Progress { get; init; }

    /// <summary>Null for a run that shows no count of scenes.</summary>
    internal SceneSyncProgress? Synced { get; init; }

    internal void Say(string step)
    {
        if (Synced is { } synced)
        {
            synced.Say(step);
        }
        else
        {
            Progress?.Report(0d, step);
        }
    }
}

internal sealed class LinkAiming(
    LibraryRoots roots, WhisparrTargets targets, ReportedRootPort reportedRoots, OutboundRefusals refusals)
{
    internal const string NothingLinked = "No files were linked.";

    internal static string NothingLinkedSentence(bool markListed)
        => markListed
            ? "No files were linked, and older scenes may not be monitored."
            : NothingLinked;

    // Null where no Whisparr is connected any more.
    internal async Task<LinkTarget?> AtAsync(
        string? checkedAddress, string nothingLinked, CancellationToken ct)
        => await targets.ResolveForRunAsync(checkedAddress, ct).ConfigureAwait(false) is { } target
            ? For(target, nothingLinked)
            : null;

    internal LinkTarget For(WhisparrTarget target, string nothingLinked)
        => target.Source is { } source
            ? At(target, source)
            : throw new InvalidOperationException(nothingLinked + " " + RunRefusal.SourceNotRead);

    internal LinkTarget At(WhisparrTarget target, MetadataSource source) => new(target, source, roots.Read());

    // The target is null where no Whisparr is connected any more.
    //
    // A library path that Whisparr has no known path for is stored however the pass ended, because
    // the settings page asks for its path.
    internal async Task<LinkRun> RunAsync(LinkTarget? target, Func<LinkPass, Task> work, CancellationToken ct)
    {
        if (target is null)
        {
            return new LinkRun();
        }

        if (await reportedRoots.ReadAsync(target.Whisparr.Instance, ct).ConfigureAwait(false) is not { } instanceRoots)
        {
            return LinkRun.RootsUnread;
        }

        var pass = new LinkPass(target, instanceRoots, new LinkTally());
        var ending = await RunReport.EndingOfAsync(() => work(pass), ct).ConfigureAwait(false);
        var run = pass.Tally.Total with { Ending = ending };
        await refusals.RecordAsync(run.AddressRefusals).ConfigureAwait(false);
        return run;
    }
}
