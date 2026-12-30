using System.Diagnostics;
using Cove.Core.Common;
using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Options;
using WhisparrSync.Paths;

namespace WhisparrSync.Import;

// The only place a file becomes a library item. Both ingest channels enter here.
internal sealed class ImportCore(
    ArrivedFiles files,
    CoveLibraryPort library,
    OptionsWriter options,
    ImportFollowUp followUp,
    DeliveredIdentities identities,
    SerialGate<ImportCore> gate,
    ILogger<ImportCore> log)
{
    // One at a time, because both channels can bring one file at the same moment. The second has to
    // read the library after the first has added the file, or it adds it again once Renamer has
    // moved it.
    public Task<ImportOutcome> IngestAsync(ImportCandidate candidate, CancellationToken ct)
        => gate.RunAsync(this, (core, token) => core.IngestAloneAsync(candidate, token), ct);

    public Task ScanImportedAsync(CancellationToken ct) => followUp.ScanImportedAsync(library, ct);

    private async Task<ImportOutcome> IngestAloneAsync(ImportCandidate candidate, CancellationToken ct)
    {
        if (identities.HasNoMetadataServer(candidate))
        {
            return ImportOutcome.HeldForMetadataServer;
        }

        var (reading, rootsRead) = await files.ReadAsync(candidate.ReportedPath, ct).ConfigureAwait(false);

        if (reading.Refusal is { } refusal)
        {
            return await RefusedAsync(
                candidate,
                reading,
                CauseOf(refusal, rootsRead),
                ct).ConfigureAwait(false);
        }

        // None and more than one are separate refusals, because the user acts on them differently.
        var verified = PathCandidateGuard.Verified(
            [.. reading.Candidates.Select(path => new ProbedCandidate(path, FilePathPort.Probe(path)))],
            candidate.ReportedSize);
        if (verified is not [var path])
        {
            var unresolved = verified.Count == 0
                ? ImportRefusalCause.NotFoundUnderAnyRoot
                : ImportRefusalCause.AmbiguousCandidates;
            return await HeldUnderAnotherNameAsync(candidate, reading, unresolved, ct).ConfigureAwait(false)
                ?? await RefusedAsync(candidate, reading, unresolved, ct).ConfigureAwait(false);
        }

        // Whisparr reports back a name this extension gave it for a file the library already holds,
        // so there is nothing to place or register.
        //
        // The root is still cleared, because its path could be read, as on any other delivery.
        if (files.IsALinkComposedHere(path))
        {
            await TakenAsync(candidate, reading, ct).ConfigureAwait(false);
            return ImportOutcome.InLibrary;
        }

        var identity = await identities.ReadAsync(candidate, ct).ConfigureAwait(false);
        if (identity is { Video.Refusal.Kind: RefusalKind.SeveralIdentitiesInThisNamespace })
        {
            return await RefusedAsync(
                    candidate,
                    reading,
                    ImportRefusalCause.AmbiguousIdentity,
                    ct)
                .ConfigureAwait(false);
        }

        // The two channels register one file once, because each delivery reads the library again
        // and nothing is kept per file.
        //
        // Cove's import detects no moves, so the same file at a new path makes a second item unless
        // the item is passed.
        var repointedTo = identity?.Video.Value;

        // Before the already-held reading, which asks about the path the library will hold. For a
        // file downloaded into the tree that is the placed one.
        var held = await files.HeldFileOfAsync(candidate, path, repointedTo, ct).ConfigureAwait(false);
        if ((held.Same?.Path ?? files.Placed(path, held.Beside, ct))
            is not { } libraryPath)
        {
            return await RefusedAsync(
                candidate,
                reading,
                ImportRefusalCause.NotPlacedInLibrary,
                ct).ConfigureAwait(false);
        }

        // The row is used as it was read, because a rename can change its path meanwhile.
        var row = held.Same is { } same
            ? new HeldFile(same.FileId, repointedTo)
            : await library.HeldFileAtAsync(libraryPath, ct).ConfigureAwait(false);
        if (await AlreadyHeldAsync(candidate, reading, row, identity, repointedTo, ct)
                .ConfigureAwait(false) is { } settled)
        {
            return settled;
        }

        // Before the import. Cove announces it, and Renamer can then be moving the item's other
        // files, which are at neither path for a moment.
        var deleted = await DeletedBesideAsync(libraryPath, repointedTo, ct).ConfigureAwait(false);
        if (await library.ImportVideoAsync(libraryPath, repointedTo, ct).ConfigureAwait(false)
            is not { } imported)
        {
            return await RefusedAsync(
                candidate,
                reading,
                ImportRefusalCause.Unreadable,
                ct).ConfigureAwait(false);
        }

        await SettleAsync(reading, imported, repointedTo, deleted, identity, ct).ConfigureAwait(false);
        await TakenAsync(candidate, reading, ct).ConfigureAwait(false);
        return ImportOutcome.InLibrary;
    }

    // A file renamed or moved since its import is not at the path the delivery names. It is in the
    // library where the scene's video holds a file of the same size. That says nothing about its
    // root, because no file was found there.
    private async Task<ImportOutcome?> HeldUnderAnotherNameAsync(
        ImportCandidate candidate,
        PathCandidateReading reading,
        ImportRefusalCause cause,
        CancellationToken ct)
    {
        if (cause is ImportRefusalCause.AmbiguousCandidates
            || (candidate.RecordedSize ?? candidate.ReportedSize) is not { } size
            || await identities.ReadAsync(candidate, ct).ConfigureAwait(false)
                is not { Video.Value: { } video } identity)
        {
            return null;
        }

        var held = await library.HeldNamesOfAsync(video, ct).ConfigureAwait(false);
        return held.FirstOrDefault(name => ArrivedFiles.SizeAt(name.Path) == size) is { } sameFile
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
            await DetachSupersededAsync(
                    upgraded, imported.HeldBefore, deleted, keepsParts: identity is DeliveredMovie, ct)
                .ConfigureAwait(false);
        }

        var detailsSaved = identity is { } named
            && await identities.SettleAsync(named, imported.VideoId, ct).ConfigureAwait(false);

        if (imported.FileId is { } added)
        {
            await followUp.StartAsync(
                    new TakenFile(
                        imported.VideoId,
                        added,
                        identity?.SceneId,
                        InATree: reading.Candidates.Any(files.IsInsideATree),
                        MayBeNew: repointedTo is null,
                        detailsSaved),
                    library,
                    ct)
                .ConfigureAwait(false);
        }
    }

    // Whisparr deletes the file it replaces. That is only a link where Cove linked the file, and
    // the library's own file where Whisparr downloaded into the library. Left on the item, the
    // deleted file is still the one Cove plays.
    //
    // A drive that is not connected looks the same as a deleted file. The new file was read in its
    // folder, so a file missing from that folder is gone.
    private async Task<IReadOnlyList<int>> DeletedBesideAsync(
        string arrived, int? repointedTo, CancellationToken ct)
        => repointedTo is { } item
            ? [.. (await library.HeldNamesOfAsync(item, ct).ConfigureAwait(false))
                .Where(name => string.Equals(
                        Path.GetDirectoryName(name.Path),
                        Path.GetDirectoryName(arrived),
                        FilesystemPaths.PathComparison)
                    && !FilePathPort.Probe(name.Path).Exists)
                .Select(name => name.FileId)]
            : [];

    // Whisparr can keep a movie in several files, and reports each part on its own. So another file of a
    // movie goes only where Whisparr deleted it.
    private async Task DetachSupersededAsync(
        int videoId,
        IReadOnlyList<int> heldBefore,
        IReadOnlyList<int> deleted,
        bool keepsParts,
        CancellationToken ct)
    {
        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        var superseded = stored.UpgradeBehavior == UpgradeBehavior.Replace && !keepsParts ? heldBefore : deleted;
        if (superseded.Count > 0)
        {
            await library.DetachSupersededFilesAsync(videoId, superseded, ct).ConfigureAwait(false);
        }
    }

    private static ImportRefusalCause CauseOf(PathCandidateRefusal refusal, bool rootsRead)
        => refusal switch
        {
            PathCandidateRefusal.NoReportedRoots => rootsRead
                ? ImportRefusalCause.NoWhisparrRootFolders
                : ImportRefusalCause.WhisparrRootFoldersNotRead,
            PathCandidateRefusal.PathOutsideEveryReportedRoot
                => ImportRefusalCause.OutsideWhisparrRootFolders,
            PathCandidateRefusal.NoLibraryRoots => ImportRefusalCause.NoLibraryFolders,
            PathCandidateRefusal.EveryCandidateEscapedItsRoot
                => ImportRefusalCause.NotFoundUnderAnyRoot,
            _ => throw new UnreachableException(),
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
            // Stamped as well, this item would be the second to carry the identifier, and every
            // later delivery of the scene would be refused as ambiguous.
            if (repointedTo is { } named && named != holder)
            {
                return await RefusedAsync(
                        candidate,
                        reading,
                        ImportRefusalCause.HeldByAnotherVideo,
                        ct)
                    .ConfigureAwait(false);
            }

            // The identity is still written, because the channel that arrived first may have read
            // no identifier.
            var detailsSaved = identity is { } carried
                && await identities.SettleAsync(carried, holder, ct).ConfigureAwait(false);

            // The follow-up covers the item in case the delivery that registered it was interrupted
            // before it noted it.
            await followUp.StartAsync(
                    new TakenFile(
                        holder,
                        row.FileId,
                        identity?.SceneId,
                        InATree: reading.Candidates.Any(files.IsInsideATree),
                        MayBeNew: true,
                        detailsSaved,
                        FollowedBefore: candidate.ReadByAnEarlierPass),
                    library,
                    ct)
                .ConfigureAwait(false);

            await TakenAsync(candidate, reading, ct).ConfigureAwait(false);
            return ImportOutcome.InLibrary;
        }

        // A row the Replace behavior left behind. Cove's import raises for it when it is handed no
        // item.
        return repointedTo is null
            ? await RefusedAsync(
                    candidate,
                    reading,
                    ImportRefusalCause.HeldWithoutScene,
                    ct)
                .ConfigureAwait(false)
            : null;
    }

    // The root is logged and not the path, which the caller supplied.
    private async Task<ImportOutcome> RefusedAsync(
        ImportCandidate candidate,
        PathCandidateReading reading,
        ImportRefusalCause cause,
        CancellationToken ct)
    {
        WhisparrSyncLog.ImportRefused(log, cause, reading.RefusalRoot);
        await RecordAsync(reading.RefusalRoot, candidate, cause, ct).ConfigureAwait(false);

        return cause is ImportRefusalCause.WhisparrRootFoldersNotRead
            ? ImportOutcome.RootFoldersNotRead
            : ImportOutcome.Refused;
    }

    private async Task RecordAsync(
        string root,
        ImportCandidate candidate,
        ImportRefusalCause cause,
        CancellationToken ct)
        => await options.MutateAsync(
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

    // Null where the path or the identifier is past its stored bound. From a shortened value, the
    // import would look for a different file or scene.
    private static ImportRefusalDelivery? KeptDeliveryOf(ImportCandidate candidate)
        => candidate.ReportedPath.Length > ImportRefusalEntry.PathMaxLength
            || (candidate.Movie?.ForeignId ?? candidate.RemoteId)?.Length > ImportRefusalDelivery.RemoteIdMaxLength
                ? null
                : new ImportRefusalDelivery
                {
                    Source = candidate.Source,
                    RemoteId = candidate.RemoteId,
                    MovieId = candidate.Movie?.ForeignId,
                    ReportedSize = candidate.ReportedSize,
                };

    // A file that is now taken, by an import or because it was already there.
    private async Task TakenAsync(
        ImportCandidate candidate, PathCandidateReading reading, CancellationToken ct)
    {
        await options.MutateAsync(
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
            followUp.NoteScene(candidate.RemoteId);
        }
    }

    private static WhisparrSyncOptions WithRefusals(
        WhisparrSyncOptions stored, List<ImportRootRefusals> refusals)
        => stored with
        {
            InstanceSettings = stored.InstanceSettings with { ImportRefusals = refusals },
        };
}
