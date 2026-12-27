using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Paths;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Linking;

/// <summary>The Whisparr one job links files for, and Cove's library paths.</summary>
/// <remarks><c>Source</c> is the metadata source that Whisparr knows scenes by.</remarks>
internal sealed record LinkTarget(
    WhisparrTarget Whisparr, MetadataSource Source, IReadOnlyList<string> CoveRoots);

/// <summary>One pass over scenes, with the root folders Whisparr had when it started.</summary>
internal sealed record LinkPass(
    LinkTarget Target, IReadOnlyList<OfferedRootFolder> InstanceRoots, LinkTally Tally)
{
    internal WhisparrTarget Whisparr => Target.Whisparr;
}

/// <summary>Answers which Whisparr a job links files for, and runs the pass that links them.</summary>
internal sealed class LinkAiming(
    LibraryRoots roots, WhisparrTargets targets, ReportedRootPort reportedRoots, OutboundRefusals refusals)
{
    internal const string NothingLinked = "No files were linked.";

    internal static string NothingLinkedSentence(bool markListed)
        => markListed
            ? "No files were linked and the older scenes were not monitored."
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
    // A library path that Whisparr has no known path for is stored however the pass ended, because the
    // settings page asks for its path.
    internal async Task<LinkRun> RunAsync(LinkTarget? target, Func<LinkPass, Task> work, CancellationToken ct)
    {
        if (target is null)
        {
            return new LinkRun();
        }

        if (await reportedRoots.ReadAsync(ct).ConfigureAwait(false) is not { } instanceRoots)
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
