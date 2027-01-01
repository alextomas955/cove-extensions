using System.Diagnostics;
using Cove.Core.Common;
using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Options;
using WhisparrSync.Paths;
using WhisparrSync.Whisparr;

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

    /// <summary>
    /// Takes the files that Whisparr deleted off the list of those that did not arrive. Asks about each listed
    /// file that is not in <paramref name="asked"/>, and about no more once Whisparr does not answer.
    /// </summary>
    /// <returns>The listed files that it has asked about, for the next call of the same pass.</returns>
    public async Task<IReadOnlyList<ImportRefusalEntry>> ForgetDeletedAsync(
        WhisparrInstance instance, IReadOnlyList<ImportRefusalEntry> asked, CancellationToken ct)
    {
        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        List<ImportRefusalEntry> there = [];
        List<ImportRefusalEntry> gone = [];
        foreach (var listed in stored.InstanceSettings.ImportRefusals.SelectMany(root => root.NewestPaths))
        {
            if (listed.HeldId is not { } heldId || asked.Contains(listed))
            {
                there.Add(listed);
                continue;
            }

            var deleted = await instance.ReadIsDeletedAsync(heldId, listed.IsOf, ct).ConfigureAwait(false);
            if (deleted.NotAnswered)
            {
                break;
            }

            (deleted.Value is true ? gone : there).Add(listed);
        }

        if (gone.Count > 0)
        {
            await options.MutateAsync(
                current => WithRefusals(
                    current, ImportRefusalProjector.Forget(current.InstanceSettings.ImportRefusals, gone)),
                ct).ConfigureAwait(false);
        }

        return there;
    }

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

        // Whisparr reports back a file of the library that it was given for a scene, so there is nothing to
        // register. For a movie, this is what says that the video is one.
        var row = await library.HeldFileAtAsync(path, ct).ConfigureAwait(false);
        if (row?.VideoId is { } given
            && await GivenBackAsync(candidate, given, ct).ConfigureAwait(false) is { } unchanged)
        {
            return unchanged;
        }

        var identity = await identities.ReadAsync(candidate, ct).ConfigureAwait(false);
        var repointedTo = identity?.VideoFor(row?.VideoId);
        if (repointedTo is null && identity is { Videos.Count: > 1 })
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
        if (await AlreadyHeldAsync(candidate, reading, row, identity, repointedTo, movedFrom: null, ct)
                .ConfigureAwait(false) is { } settled)
        {
            return settled;
        }

        // Before the import. Cove announces it, and Renamer can then be moving the item's other
        // files, which are at neither path for a moment.
        var deleted = await DeletedBesideAsync(path, repointedTo, ct).ConfigureAwait(false);
        if (await library.ImportVideoAsync(path, repointedTo, ct).ConfigureAwait(false)
            is not { } imported)
        {
            return await RefusedAsync(
                candidate,
                reading,
                ImportRefusalCause.Unreadable,
                ct).ConfigureAwait(false);
        }

        await SettleAsync(imported, path, repointedTo, deleted, identity, ct).ConfigureAwait(false);
        await TakenAsync(candidate, ct).ConfigureAwait(false);
        return ImportOutcome.InLibrary;
    }

    // Null where the file is not one that Whisparr only reports back. A download that is listed was read before
    // and not taken.
    private async Task<ImportOutcome?> GivenBackAsync(ImportCandidate candidate, int videoId, CancellationToken ct)
    {
        if (!await identities.IsGivenBackAsync(candidate, videoId, ct).ConfigureAwait(false)
            || (!candidate.IsInPlace && await IsListedAsync(candidate.ReportedPath, ct).ConfigureAwait(false)))
        {
            return null;
        }

        await TakenAsync(candidate, ct).ConfigureAwait(false);
        return ImportOutcome.InLibrary;
    }

    private async Task<bool> IsListedAsync(string path, CancellationToken ct)
        => (await options.LoadAsync(ct).ConfigureAwait(false)).InstanceSettings.ImportRefusals
            .Exists(root => root.NewestPaths.Any(listed => listed.IsOf(path)));

    // A file renamed or moved since its import is not at the path the delivery names. It is in the
    // library where a video of the scene holds a file of the same size.
    private async Task<ImportOutcome?> HeldUnderAnotherNameAsync(
        ImportCandidate candidate,
        PathCandidateReading reading,
        ImportRefusalCause cause,
        CancellationToken ct)
    {
        if (cause is ImportRefusalCause.AmbiguousCandidates
            || (candidate.RecordedSize ?? candidate.ReportedSize) is not { } size
            || await identities.ReadAsync(candidate, ct).ConfigureAwait(false) is not { } identity
            || await OfThisSizeAsync(identity, size, ct).ConfigureAwait(false) is not { Count: > 0 } ofThisSize)
        {
            return null;
        }

        // Two copies of a scene can have one size. The one that Whisparr is noted to have then counts.
        if ((ofThisSize is [var only] ? only : ofThisSize.Find(file => file.IsNoted)) is not { } sameFile)
        {
            return await RefusedAsync(candidate, reading, ImportRefusalCause.AmbiguousIdentity, ct)
                .ConfigureAwait(false);
        }

        if (await GivenBackAsync(candidate, sameFile.VideoId, ct).ConfigureAwait(false) is { } unchanged)
        {
            return unchanged;
        }

        // The event of a move tells Whisparr only of a noted file, so a file that moved before is told of
        // here. The history check reads a record more than once, and the file is noted by the next time.
        //
        // A file that the library has at one of the places did not move. Its drive is away.
        var hasMoved = !reading.Candidates.Contains(sameFile.Path, FilesystemPaths.PathComparer)
            && !sameFile.IsNoted;
        var movedFrom = hasMoved ? reading.Candidates[0] : null;
        return await AlreadyHeldAsync(
                candidate, reading, new HeldFile(sameFile.FileId, sameFile.VideoId), identity, sameFile.VideoId, movedFrom, ct)
            .ConfigureAwait(false);
    }

    // One file at most of each video.
    private async Task<List<SameSizedFile>> OfThisSizeAsync(
        DeliveredIdentity identity, long size, CancellationToken ct)
    {
        List<SameSizedFile> found = [];
        foreach (var video in identity.Videos)
        {
            var held = await library.HeldNamesOfAsync(video, ct).ConfigureAwait(false);
            if (held.FirstOrDefault(name => (ArrivedFiles.SizeAt(name.Path) ?? name.Size) == size) is not { } file)
            {
                continue;
            }

            var isNoted = await identities.IsNotedAsync(identity, video, ct).ConfigureAwait(false);
            found.Add(new SameSizedFile(video, file.FileId, file.Path, isNoted));
        }

        return found;
    }

    private sealed record SameSizedFile(int VideoId, int FileId, string Path, bool IsNoted);

    private async Task SettleAsync(
        LibraryImport imported,
        string arrivedAt,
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
            && await identities.SettleAsync(named, imported.VideoId, arrivedAt, ct).ConfigureAwait(false);

        if (imported.FileId is { } added)
        {
            await followUp.StartAsync(
                    new TakenFile(
                        imported.VideoId,
                        added,
                        detailsSaved),
                    library,
                    ct)
                .ConfigureAwait(false);
        }
    }

    // Whisparr deletes the file it replaces, which is the library's own. Left on the item, the deleted file
    // is still the one Cove plays.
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

    // Null where the library holds no file for this delivery and the ingest carries on. movedFrom is where
    // Whisparr has the file, when Whisparr is still to be told that it is elsewhere.
    private async Task<ImportOutcome?> AlreadyHeldAsync(
        ImportCandidate candidate,
        PathCandidateReading reading,
        HeldFile? held,
        DeliveredIdentity? identity,
        int? repointedTo,
        string? movedFrom,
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
                && await identities.SettleAsync(carried, holder, movedFrom, ct).ConfigureAwait(false);

            // The follow-up covers the item in case the delivery that registered it was interrupted
            // before it noted it.
            await followUp.StartAsync(
                    new TakenFile(
                        holder,
                        row.FileId,
                        detailsSaved,
                        FollowedBefore: candidate.ReadByAnEarlierPass && movedFrom is null),
                    library,
                    ct)
                .ConfigureAwait(false);

            await TakenAsync(candidate, ct).ConfigureAwait(false);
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
                    new ImportRefusalEntry
                    {
                        Path = candidate.ReportedPath,
                        Cause = cause,
                        HeldId = candidate.HeldId,
                        Delivery = KeptDeliveryOf(candidate),
                    },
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
                    RecordedAt = candidate.RecordedAt,
                    IsInPlace = candidate.IsInPlace,
                };

    // A file that is now taken, by an import or because it was already there.
    private async Task TakenAsync(ImportCandidate candidate, CancellationToken ct)
    {
        await options.MutateAsync(
            stored => WithRefusals(
                stored,
                ImportRefusalProjector.Succeed(
                    stored.InstanceSettings.ImportRefusals, candidate.ReportedPath)),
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
