using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Library;
using WhisparrSync.Setup;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;
using JobUnitOutcome = Cove.Core.Interfaces.JobUnitOutcome;

namespace WhisparrSync.Linking;

// With a file row named, that file alone is linked and imported, in the library path it is in.
internal sealed record SceneToLink(int CoveId, string RemoteId, int? FileId);

internal sealed class SceneLinking(
    SetupRecheck setup,
    LinkAiming aiming,
    EntityFiles files,
    OwnedScenePort library,
    SceneHandOver scenes)
{
    // Answers why where a setup check failed and nothing was sent, and null otherwise.
    //
    // answered is told each scene Whisparr's answers settled, and whether Whisparr took its files
    // or already records them. A scene it is not told of can be tried again. It is told during the
    // run, so a run that ends in an error has still told what it settled.
    internal async Task<string?> RunAsync(
        IReadOnlyList<SceneToLink> linking,
        Action<SceneToLink, bool> answered,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
        if (refused is not null)
        {
            var notReady = SetupGate.NothingChangedSentence + " " + refused;
            RunReport.ReportLinking(progress, JobUnitOutcome.Failed);
            progress.SetSummary(notReady);
            return notReady;
        }

        var target = await aiming.AtAsync(checkedAddress, LinkAiming.NothingLinked, ct).ConfigureAwait(false);
        var run = await aiming.RunAsync(target, pass => LinkEachAsync(pass, linking, answered, ct), ct)
            .ConfigureAwait(false);

        // The user named these scenes, so one Whisparr has no entry for is work left undone. An
        // entity's run passes over such scenes, because its scope can leave them out on purpose.
        new RunReport(LinkSummary.Of(run), run.Ending)
        {
            Unfinished = run.LeftFilesUnlinked || run.ScenesWithoutAnEntry > 0,
        }.End(progress, ct);

        return null;
    }

    // Whether Whisparr took a scene's files is read from a tally of that scene alone. The tally
    // counts for the run also where the scene was stopped.
    private async Task LinkEachAsync(
        LinkPass pass,
        IReadOnlyList<SceneToLink> linking,
        Action<SceneToLink, bool> answered,
        CancellationToken ct)
    {
        foreach (var scene in linking)
        {
            pass.Whisparr.Unanswered.ThrowIfStopped();
            var ofScene = pass with { Tally = new LinkTally() };
            bool isAnswered;
            try
            {
                isAnswered = await LinkAsync(ofScene, scene, ct).ConfigureAwait(false);
            }
            finally
            {
                pass.Tally.Add(ofScene.Tally.Total);
            }

            if (isAnswered)
            {
                answered(scene, ofScene.Tally.Total is { FilesAttached: > 0, FilesRefused: 0 });
            }
        }
    }

    // False where Whisparr gave no answer that says what it did with the scene. A scene that names
    // no file is placed by the folder its first file is in, as an entity's run places it. A file or
    // a scene that left the library is settled: there is nothing to link.
    private async Task<bool> LinkAsync(LinkPass pass, SceneToLink scene, CancellationToken ct)
    {
        string? onlyFile = null;
        string? folder;
        if (scene.FileId is { } fileId)
        {
            // The video can have another ID since the file was noted. Linked now, the file would go to a scene
            // that the video has no more.
            var owners = await library
                .ReadOwnersAsync(IdentityEndpoint.StandardFor(pass.Target.Source), [scene.RemoteId], ct)
                .ConfigureAwait(false);
            if (!owners[scene.RemoteId].Contains(scene.CoveId))
            {
                return true;
            }

            var file = await files.PlaceOfFileAsync(scene.CoveId, fileId, ct).ConfigureAwait(false);
            folder = file?.Folder;
            onlyFile = file?.Path;
        }
        else
        {
            folder = await files.FolderOfAsync(scene.CoveId, ct).ConfigureAwait(false);
        }

        return folder is null
            || await scenes.HandOverAsync(pass, folder, scene.RemoteId, onlyFile, ct).ConfigureAwait(false)
                is null;
    }
}
