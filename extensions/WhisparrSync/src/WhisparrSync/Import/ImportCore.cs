using Cove.Core.Common;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Linking;
using WhisparrSync.Options;
using WhisparrSync.Providers;
using WhisparrSync.Renaming;

namespace WhisparrSync.Import;

// Both ingest channels enter here, and this is the only place a file becomes a library item, so the
// classification, the refusals and the bookkeeping have one writer.
internal sealed class ImportCore(
    ReportedRootPort reportedRoots,
    ICoveLibraryPort library,
    ImportFilesystem filesystem,
    OptionsWriting writing,
    ImportFollowUp followUp,
    ProviderEndpointPort providers,
    ILogger log)
{
    // Both channels can bring one file at the same moment. The second one has to read the library
    // after the first has added the file, or it adds the file again once Renamer has moved it.
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    public async Task<ImportOutcome> IngestAsync(ImportCandidate candidate, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(candidate);

        await OneAtATime.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await IngestAloneAsync(candidate, ct).ConfigureAwait(false);
        }
        finally
        {
            OneAtATime.Release();
        }
    }

    private async Task<ImportOutcome> IngestAloneAsync(ImportCandidate candidate, CancellationToken ct)
    {
        // Before anything is read or recorded.
        if (await HasNoMetadataServerAsync(candidate.Source, ct).ConfigureAwait(false))
        {
            return ImportOutcome.HeldForMetadataServer;
        }

        var declared = await reportedRoots.ReadAsync(ct).ConfigureAwait(false);
        var reading = ReadingOf(candidate.ReportedPath, declared ?? []);

        if (reading.Refusal is { } refusal)
        {
            return await RefusedAsync(
                candidate,
                reading,
                declared is null ? ImportOutcome.RefusedReportedRootsUnread : OutcomeOf(refusal),
                RecordedCauseOf(refusal),
                ct).ConfigureAwait(false);
        }

        var resolution = PathCandidateGuard.Resolve(
            [.. reading.Candidates.Select(path => new ProbedCandidate(path, filesystem.Paths.Probe(path)))],
            candidate.ReportedSize);
        if (resolution.Path is not { } path)
        {
            return await HeldUnderAnotherNameAsync(candidate, reading, resolution.Cause, ct)
                .ConfigureAwait(false) ?? await RefusedAsync(
                candidate,
                reading,
                resolution.Cause == ImportRefusalCause.AmbiguousCandidates
                    ? ImportOutcome.RefusedAmbiguous
                    : ImportOutcome.RefusedNotFound,
                resolution.Cause,
                ct).ConfigureAwait(false);
        }

        // Before the identity read and before the placement, because neither has anything to settle
        // here. The instance is reporting back a name this extension gave it for a file the library
        // already holds, so there is nothing to place and nothing to register: the reader's own row
        // for those bytes is already there, under the name they know it by.
        //
        // The root is cleared rather than left alone. It named a path this product could read and
        // account for, which is the same evidence a working root gives on any other delivery.
        if (HandedOverLinkGuard.NamesALinkComposedHere(
                path, library.ReadLibraryRoots(), filesystem.Links.Identify))
        {
            await TakenAsync(candidate, reading, ct).ConfigureAwait(false);
            return ImportOutcome.AlreadyHeldUnderTheReadersOwnName;
        }

        var identity = await IdentifyAsync(candidate, ct).ConfigureAwait(false);
        if (identity is { Resolution.Ambiguous: true })
        {
            return await RefusedAsync(
                    candidate,
                    reading,
                    ImportOutcome.RefusedAmbiguousIdentity,
                    ImportRefusalCause.AmbiguousIdentity,
                    ct)
                .ConfigureAwait(false);
        }

        // The dedupe that makes the two channels ingest one file once between them, derived on
        // every delivery: nothing per file, per scene or per delivery is kept, so no state of this
        // extension's can disagree with the library.
        //
        // Move detection is off on the host's import path, so a byte-identical file at a new path
        // creates a second item unless the item the identifier named is passed here deliberately.
        var repointedTo = identity?.Resolution.VideoId;

        // Before the already-held reading, because that reading asks about the path the library
        // will hold, which for a file the instance downloaded into the tree is the placed one. It
        // also keeps the dedupe that makes the two ingest channels register one file once.
        var held = await HeldFileOfAsync(candidate, path, repointedTo, ct).ConfigureAwait(false);
        if ((held.Same?.Path ?? await PlacedAsync(path, held.Beside, ct).ConfigureAwait(false))
            is not { } libraryPath)
        {
            return await RefusedAsync(
                candidate,
                reading,
                ImportOutcome.RefusedArrivalNotPlaced,
                ImportRefusalCause.NotPlacedInLibrary,
                ct).ConfigureAwait(false);
        }

        // The row found above is used as it was read, because a rename can change its path meanwhile.
        var row = held.Same is { } same
            ? new HeldFile(same.FileId, repointedTo)
            : await library.HeldFileAtAsync(libraryPath, ct).ConfigureAwait(false);
        if (await AlreadyHeldAsync(candidate, reading, row, identity, repointedTo, ct)
                .ConfigureAwait(false) is { } settled)
        {
            return settled;
        }

        // Before the import. The host announces it, and Renamer can then be moving the item's other
        // files, which are at neither path for a moment.
        var deleted = await DeletedBesideAsync(libraryPath, repointedTo, ct).ConfigureAwait(false);
        var imported = await library.ImportVideoAsync(libraryPath, repointedTo, ct)
            .ConfigureAwait(false);
        if (await HostRefusedAsync(candidate, reading, imported, ct).ConfigureAwait(false)
            is { } declined)
        {
            return declined;
        }

        await SettleAsync(reading, imported, repointedTo, deleted, identity, ct).ConfigureAwait(false);
        await TakenAsync(candidate, reading, ct).ConfigureAwait(false);
        return ImportOutcome.Imported;
    }

    // A file renamed or moved since it was imported leaves nothing at the path the delivery names. It
    // is in the library where the scene's video holds a file of the same size, so there is nothing to
    // list. Its success says nothing about its root: no file was found there.
    private async Task<ImportOutcome?> HeldUnderAnotherNameAsync(
        ImportCandidate candidate,
        PathCandidateReading reading,
        ImportRefusalCause? cause,
        CancellationToken ct)
    {
        if (cause is ImportRefusalCause.AmbiguousCandidates
            || (candidate.RecordedSize ?? candidate.ReportedSize) is not { } size
            || await IdentifyAsync(candidate, ct).ConfigureAwait(false)
                is not { Resolution.VideoId: { } video } identity)
        {
            return null;
        }

        var held = await library.HeldNamesOfAsync(video, ct).ConfigureAwait(false);
        return held.FirstOrDefault(name => SizeAt(name.Path) == size) is { } sameFile
            ? await AlreadyHeldAsync(
                    candidate with { FollowsANewerRefusal = true },
                    reading,
                    new HeldFile(sameFile.FileId, video),
                    identity,
                    video,
                    ct)
                .ConfigureAwait(false)
            : null;
    }

    // Null where there is no file to size.
    private long? SizeAt(string path) => filesystem.Paths.Probe(path).Size;

    // How far the instance's clock and Cove's can be apart. A replacement for a damaged file arrives
    // later than this after it.
    private static readonly TimeSpan ClockDifference = TimeSpan.FromMinutes(5);

    // Same is the item's file made from this arrival, where it holds one. Beside is a path the item
    // already holds, whose folder a new file goes in.
    private readonly record struct HeldFiles(HeldName? Same, string? Beside);

    // The file of an earlier delivery can have been renamed or moved since, so the arrival is compared
    // with the files the item holds before it is given a name. A new name for a file the item already
    // holds would be registered as a second one.
    //
    // A move to another drive copies the file, so its identity changes and its size does not. Two
    // mounts of one drive also copy, and report one volume. The size alone does not settle it: the same
    // release can be downloaded again to replace a damaged file. A file made from this arrival was added
    // to the library after the instance recorded the import, and the damaged one before it. The modified
    // time cannot tell them apart, because Renamer's copy to another drive gets a new one.
    //
    // The size is the one the library recorded and not one read at the held path, where no file is
    // while Renamer moves it.
    private async Task<HeldFiles> HeldFileOfAsync(
        ImportCandidate candidate, string path, int? repointedTo, CancellationToken ct)
    {
        IReadOnlyList<HeldName> held =
            repointedTo is { } item && TreePathGuard.IsInsideATree(path, library.ReadLibraryRoots())
                ? await library.HeldNamesOfAsync(item, ct).ConfigureAwait(false)
                : [];
        if (held.Count > 0 && filesystem.Links.Identify(path) is { } arrival)
        {
            if (held.FirstOrDefault(name => arrival.Equals(filesystem.Links.Identify(name.Path)))
                is { } sameFile)
            {
                return new HeldFiles(sameFile, null);
            }

            if (candidate.RecordedAt is { } recordedAt
                && SizeAt(path) is { } size
                && held.FirstOrDefault(name => name.AddedAtUtc >= recordedAt - ClockDifference
                    && name.Size == size) is { } movedFile)
            {
                return new HeldFiles(movedFile, null);
            }
        }

        return new HeldFiles(null, held.Count > 0 ? held[0].Path : null);
    }

    // Where the library keeps a new file, or null where it cannot be placed.
    private Task<string?> PlacedAsync(string path, string? beside, CancellationToken ct)
        => ArrivalPlacementStep.PlaceAsync(
            path, library.ReadLibraryRoots(), _ => Task.FromResult(beside), filesystem.Links, ct);

    private async Task SettleAsync(
        PathCandidateReading reading,
        LibraryImport imported,
        int? repointedTo,
        IReadOnlyList<int> deleted,
        DeliveredIdentity? identity,
        CancellationToken ct)
    {
        if (repointedTo is { } upgraded)
        {
            await DetachSupersededAsync(upgraded, imported.HeldBefore, deleted, ct).ConfigureAwait(false);
        }

        var detailsSaved = identity is { } named
            && imported.VideoId is { } item
            && await StampAndEnrichAsync(named, item, ct).ConfigureAwait(false);

        if (imported is { VideoId: { } holder, FileId: { } added })
        {
            await FollowUpAsync(
                    reading,
                    new TakenFile(holder, added, repointedTo is null, detailsSaved),
                    identity,
                    ct)
                .ConfigureAwait(false);
        }
    }

    // DetailsSaved is set by the one delivery that gave the video its details.
    private sealed record TakenFile(int VideoId, int FileId, bool MayBeNew, bool DetailsSaved);

    // Renamer acts on an update, and Cove raises only a creation for a new video, before it has the
    // details Renamer names it from. So the update is raised here, once: by the delivery that saved the
    // details, or by the job that links the scene, where a rename would otherwise make Whisparr lose
    // the file. Both note the file for the scan after the rename. The rename is not waited for, because
    // it can copy the file to another drive and Whisparr waits for the answer to a delivery.
    //
    // Cove itself raises an update for a new file of a video it already has. No answer says when that
    // rename ends, so while Renamer is active no scan starts before the quiet period.
    private async Task FollowUpAsync(
        PathCandidateReading reading,
        TakenFile file,
        DeliveredIdentity? identity,
        CancellationToken ct)
    {
        var libraryRoots = library.ReadLibraryRoots();
        if (!followUp.Renamer.IsActive)
        {
            await followUp.Scan.NoteImportedAsync(file.FileId, library, ct).ConfigureAwait(false);
        }
        else if (identity is { RemoteId: var remoteId }
            && !reading.Candidates.Any(path => TreePathGuard.IsInsideATree(path, libraryRoots)))
        {
            followUp.Renamer.NoteToLink(new DownloadToLink(
                file.VideoId, remoteId, file.FileId, file.MayBeNew || file.DetailsSaved));
        }
        else if (file.DetailsSaved)
        {
            _ = followUp.RenameThenScanAsync(file.VideoId, file.FileId);
        }
        else
        {
            followUp.NoteUnlessRenaming(file.FileId);
        }
    }

    // A scene imported while this is so would get no details, and only the next delivery of its file
    // could add them. A delivery naming no source carries no identifier to stamp.
    private async Task<bool> HasNoMetadataServerAsync(MetadataSource? source, CancellationToken ct)
        => source is { } named
            && providers.Resolve(
                named, (await writing.Store.LoadAsync(ct).ConfigureAwait(false)).MetadataProviderEndpoints)
                is null;

    // The tree sits at the top of a Cove library folder, and a Whisparr root folder may be a folder
    // inside that one. A file in the tree is then under no root the instance declares, and the folder
    // holding the tree stands in for one.
    //
    // That folder is read out of a caller-supplied path, so it counts only where it holds a declared
    // root, and it is never the root a refusal is stored or logged under.
    private PathCandidateReading ReadingOf(string reportedPath, IReadOnlyList<string> declared)
    {
        var libraryRoots = library.ReadLibraryRoots();
        var reading = PathCandidateGuard.Read(reportedPath, declared, libraryRoots);
        if (reading.Refusal is not PathCandidateRefusal.PathOutsideEveryReportedRoot
            || TreePathGuard.FolderHoldingTheTreeIn(reportedPath) is not { } holdingTheTree
            || !declared.Any(root => PathCandidateGuard.TailBelow(root, holdingTheTree) is not null))
        {
            return reading;
        }

        var inTheTree = PathCandidateGuard.Read(reportedPath, [holdingTheTree], libraryRoots);
        return inTheTree with { ReportingRoots = [] };
    }

    // Whisparr deletes the file it replaces. That is only a name in the tree for a file Cove linked, and
    // the library's own file where Whisparr downloaded into the library. Left on the item, the deleted
    // file is still the one Cove plays.
    //
    // A drive that is not connected gives the same answer as a deleted file. The new file was read in
    // its folder, so a file missing from that folder is gone.
    private async Task<IReadOnlyList<int>> DeletedBesideAsync(
        string arrived, int? repointedTo, CancellationToken ct)
        => repointedTo is { } item
            ? [.. (await library.HeldNamesOfAsync(item, ct).ConfigureAwait(false))
                .Where(name => string.Equals(
                        Path.GetDirectoryName(name.Path),
                        Path.GetDirectoryName(arrived),
                        FilesystemPaths.PathComparison)
                    && !filesystem.Paths.Probe(name.Path).Exists)
                .Select(name => name.FileId)]
            : [];

    // Only the row's video key is cleared, and no file is deleted here.
    private async Task DetachSupersededAsync(
        int videoId, IReadOnlyList<int> heldBefore, IReadOnlyList<int> deleted, CancellationToken ct)
    {
        var stored = await writing.Store.LoadAsync(ct).ConfigureAwait(false);
        var superseded = stored.UpgradeBehavior == UpgradeBehavior.Replace ? heldBefore : deleted;
        if (superseded.Count > 0)
        {
            await library.DetachSupersededFilesAsync(videoId, superseded, ct).ConfigureAwait(false);
        }
    }

    // Null when the delivery carried no identifier. Such a delivery stamps and enriches nothing,
    // and the item is still created.
    private async Task<DeliveredIdentity?> IdentifyAsync(
        ImportCandidate candidate, CancellationToken ct)
    {
        if (candidate.Source is not { } source || string.IsNullOrWhiteSpace(candidate.RemoteId))
        {
            return null;
        }

        var stored = await writing.Store.LoadAsync(ct).ConfigureAwait(false);
        var endpoint = IdentityEndpoint.Resolve(
            source,
            stored.MetadataProviderEndpoints,
            library.ReadConfiguredMetadataEndpoints());

        return new DeliveredIdentity(
            endpoint,
            candidate.RemoteId,
            await library.ResolveByRemoteIdAsync(endpoint, candidate.RemoteId, ct).ConfigureAwait(false));
    }

    // The host's merge with no import configuration overwrites its scalar fields, and no
    // configuration at that call would make it safe over a reader's own values. So it runs where the
    // item carried no row for the source before this delivery, and again only where the item has no
    // details at all, which is what a source that did not answer leaves.
    //
    // Answers whether this call gave the item its details. A source whose record is empty leaves the
    // item without any, and the merge runs again at every later delivery.
    private async Task<bool> StampAndEnrichAsync(
        DeliveredIdentity identity, int videoId, CancellationToken ct)
    {
        if (!await library.StampIdentityAsync(videoId, identity.Endpoint, identity.RemoteId, ct)
                .ConfigureAwait(false)
            && !await library.HasNoDetailsAsync(videoId, ct).ConfigureAwait(false))
        {
            return false;
        }

        try
        {
            return await library.EnrichAsync(videoId, identity.Endpoint, identity.RemoteId, ct)
                    .ConfigureAwait(false)
                && !await library.HasNoDetailsAsync(videoId, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Above the broad catch, so a shutdown classifies as cancelled rather than as a failure.
            // Conditioned on the token: a source that does not answer in time raises the same type.
            throw;
        }
        catch (EnrichmentNotCommittedException failure)
        {
            WhisparrSyncLog.EnrichmentNotCommitted(log, identity.Source, failure);
        }
#pragma warning disable CA1031 // Best-effort by the host's own documented contract.
        catch (Exception failure)
        {
            // A local rather than an argument: CA1873 reads a call in the argument of a line whose
            // level may be disabled as work that should not be done.
            var classified = WhisparrSyncLog.Classify(failure);
            WhisparrSyncLog.EnrichmentContained(log, identity.Source, classified);
        }
#pragma warning restore CA1031

        return false;
    }

    private sealed record DeliveredIdentity(
        string Endpoint, string RemoteId, IdentityResolution Resolution)
    {
        // The registrable domain, which is all a log line is given of the source.
        public string Source { get; } = EndpointMatchGuard.RegistrableDomain(Endpoint);
    }

    private static ImportOutcome OutcomeOf(PathCandidateRefusal refusal)
        => refusal switch
        {
            PathCandidateRefusal.NoReportedPath => ImportOutcome.RefusedUnreadablePayload,
            PathCandidateRefusal.NoReportedRoots => ImportOutcome.RefusedNoReportedRoots,
            PathCandidateRefusal.PathOutsideEveryReportedRoot
                => ImportOutcome.RefusedPathOutsideEveryReportedRoot,
            PathCandidateRefusal.NoLibraryRoots => ImportOutcome.RefusedNoLibraryRoots,
            PathCandidateRefusal.EveryCandidateEscapedItsRoot => ImportOutcome.RefusedNotFound,
            _ => ImportOutcome.RefusedUnreadablePayload,
        };

    // Null for a delivery that named no path, which leaves no file to list. Both channels refuse
    // that shape before it reaches the ingest.
    private static ImportRefusalCause? RecordedCauseOf(PathCandidateRefusal refusal)
        => refusal switch
        {
            PathCandidateRefusal.NoReportedRoots => ImportRefusalCause.NoWhisparrRootFolders,
            PathCandidateRefusal.PathOutsideEveryReportedRoot
                => ImportRefusalCause.OutsideWhisparrRootFolders,
            PathCandidateRefusal.NoLibraryRoots => ImportRefusalCause.NoLibraryFolders,
            PathCandidateRefusal.EveryCandidateEscapedItsRoot
                => ImportRefusalCause.NotFoundUnderAnyRoot,
            _ => null,
        };

    // Null where the library holds no file for this delivery and the ingest carries on.
    private async Task<ImportOutcome?> AlreadyHeldAsync(
        ImportCandidate candidate,
        PathCandidateReading reading,
        HeldFile? held,
        DeliveredIdentity? identity,
        int? repointedTo,
        CancellationToken ct)
    {
        if (held is not { } row)
        {
            return null;
        }

        if (row.VideoId is { } holder)
        {
            // Stamped as well, this item would be the second to carry the identifier, and every later
            // delivery of the scene would be refused as ambiguous.
            if (repointedTo is { } named && named != holder)
            {
                return await RefusedAsync(
                        candidate,
                        reading,
                        ImportOutcome.RefusedHeldByAnotherVideo,
                        ImportRefusalCause.HeldByAnotherVideo,
                        ct)
                    .ConfigureAwait(false);
            }

            // The identity is still written where the item carries none: the channel that arrives
            // first may be the one that reads no identifier.
            var detailsSaved = identity is { } carried
                && await StampAndEnrichAsync(carried, holder, ct).ConfigureAwait(false);

            // The file came from this root and is in the library, so the root is working. The
            // follow-up covers the item in case the delivery that registered it was interrupted
            // after the host committed and before it could be noted. An earlier pass that read the
            // same record has covered it, except for what waited on the item's details.
            if (!candidate.ReadByAnEarlierPass || (detailsSaved && followUp.Renamer.IsActive))
            {
                await FollowUpAsync(
                        reading,
                        new TakenFile(holder, row.FileId, MayBeNew: true, detailsSaved),
                        identity,
                        ct)
                    .ConfigureAwait(false);
            }

            await TakenAsync(candidate, reading, ct).ConfigureAwait(false);
            return ImportOutcome.AlreadyHeld;
        }

        // A row the Replace behaviour left behind. The host attaches the row to the item it is
        // handed; handed none it leaves the key unset and raises, so a delivery with no resolved
        // identity is refused here.
        return repointedTo is null
            ? await RefusedAsync(
                    candidate,
                    reading,
                    ImportOutcome.RefusedDetachedFileWithoutIdentity,
                    ImportRefusalCause.HeldWithoutScene,
                    ct)
                .ConfigureAwait(false)
            : null;
    }

    private async Task<ImportOutcome?> HostRefusedAsync(
        ImportCandidate candidate,
        PathCandidateReading reading,
        LibraryImport imported,
        CancellationToken ct)
        => imported.Outcome switch
        {
            LibraryImportOutcome.ServiceUnavailable => await RefusedAsync(
                    candidate,
                    reading,
                    ImportOutcome.RefusedHostImportUnavailable,
                    ImportRefusalCause.ImportUnavailable,
                    ct)
                .ConfigureAwait(false),
            LibraryImportOutcome.HostRefused => await RefusedAsync(
                    candidate,
                    reading,
                    ImportOutcome.RefusedHostRefusedFile,
                    ImportRefusalCause.Unreadable,
                    ct)
                .ConfigureAwait(false),
            _ => null,
        };

    // Logged where the outcome is decided rather than at each return, so every refusal is reported
    // once. The root is logged and not the offending path, which is a caller-supplied string.
    private async Task<ImportOutcome> RefusedAsync(
        ImportCandidate candidate,
        PathCandidateReading reading,
        ImportOutcome outcome,
        ImportRefusalCause? cause,
        CancellationToken ct)
    {
        WhisparrSyncLog.ImportRefused(log, outcome, reading.RefusalRoot);

        if (cause is { } recorded)
        {
            await RecordAsync(reading.RefusalRoot, candidate, recorded, ct).ConfigureAwait(false);
        }

        return outcome;
    }

    private async Task RecordAsync(
        string root,
        ImportCandidate candidate,
        ImportRefusalCause cause,
        CancellationToken ct)
        => await writing.Gate.MutateAsync(
            writing.Store,
            stored => WithRefusals(
                stored,
                ImportRefusalProjector.Refuse(
                    stored.InstanceSettings.ImportRefusals,
                    root,
                    candidate.ReportedPath,
                    cause,
                    KeptDeliveryOf(candidate),
                    onlyIfListed: candidate.ReadByAnEarlierPass)),
            ct).ConfigureAwait(false);

    // Null where the path or the identifier is past its stored bound: run again from a shortened
    // value, the import would look for a different file or scene.
    private static ImportRefusalDelivery? KeptDeliveryOf(ImportCandidate candidate)
        => candidate.ReportedPath.Length > ImportRefusalEntry.PathMaxLength
            || candidate.RemoteId?.Length > ImportRefusalDelivery.RemoteIdMaxLength
                ? null
                : new ImportRefusalDelivery
                {
                    Source = candidate.Source,
                    RemoteId = candidate.RemoteId,
                    ReportedSize = candidate.ReportedSize,
                };

    // A file that is now taken, by an import or because it was already there.
    private async Task TakenAsync(
        ImportCandidate candidate, PathCandidateReading reading, CancellationToken ct)
    {
        await writing.Gate.MutateAsync(
            writing.Store,
            stored => WithRefusals(
                stored,
                ImportRefusalProjector.Succeed(
                    stored.InstanceSettings.ImportRefusals,
                    reading.RefusalRoot,
                    candidate.ReportedPath,
                    clearsItsRoot: !candidate.FollowsANewerRefusal)),
            ct).ConfigureAwait(false);

        if (!string.IsNullOrWhiteSpace(candidate.RemoteId))
        {
            followUp.Arrived.Note(candidate.RemoteId);
        }
    }

    private static WhisparrSyncOptions WithRefusals(
        WhisparrSyncOptions stored, List<ImportRootRefusals> refusals)
        => stored with
        {
            InstanceSettings = stored.InstanceSettings with { ImportRefusals = refusals },
        };
}
