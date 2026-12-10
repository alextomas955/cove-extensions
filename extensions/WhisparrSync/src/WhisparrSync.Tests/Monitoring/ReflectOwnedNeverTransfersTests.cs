using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Linking;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// Asserted on the bytes that leave, not on the constants they are composed from: the body is
// composed below the seam a call site can see.
public sealed class ReflectOwnedNeverTransfersTests
{
    // Whisparr offers exactly these two import modes. "copy" links when it can;
    // "move" takes the file out of the library.
    private const string Linking = "copy";

    private const string Moving = "move";

    private const string TheOnlyCommand = "ManualImport";

    private const string LinksIntoPlace = """{"copyUsingHardlinks":true}""";

    private const string CopiesInstead = """{"copyUsingHardlinks":false}""";

    private const string Scene = "023bacff-8d1d-4f27-bac5-bdaf833f5616";

    // The instance's reading of one file, with everything an attach is composed from.
    private const string Attachable = """
        [{"path":"/library/scene.mp4","quality":{"quality":{"id":7}},"languages":[{"id":1}]}]
        """;

    // A file the instance read no quality for omits the member rather than sending it null, so
    // exclusion keys on absence.
    private const string Unreadable = """[{"path":"/library/scene.mp4"}]""";

    private const string Earlier = "/library/vixen/2025";
    private const string Later = "/library/vixen/2026";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AScenesFilesInTwoFoldersGoOutAsOneLinkingImport()
    {
        await using var host = (await RunOverAsync(Attachable)).Host;
        var command = Assert.Single(Commands(host));

        Assert.Equal(TheOnlyCommand, command["name"]!.GetValue<string>());
        Assert.Equal(Linking, command["importMode"]!.GetValue<string>());
        Assert.Equal(2, command["files"]!.AsArray().Count);
    }

    // Asserted over every recorded body, not the command bodies alone: the mode that reaches an
    // instance is not decided by which request this product thinks composed it.
    [Fact]
    public async Task NoOutboundBodyNamesTheModeThatMovesTheFile()
    {
        await using var host = (await RunOverAsync(Attachable)).Host;
        var sent = Bodies(host);

        Assert.NotEmpty(sent);
        Assert.Equal([Linking], ImportModes(host));
        Assert.All(
            sent,
            body => Assert.DoesNotContain(
                $"\"importMode\":\"{Moving}\"", body, StringComparison.OrdinalIgnoreCase));
    }

    // The command names are read out of the bodies and compared against an allow-set of one name,
    // so a rename, organize, delete or search command fails here without being listed.
    [Fact]
    public async Task TheWholePathNamesOneCommandAndIssuesNoDelete()
    {
        await using var host = (await RunOverAsync(Attachable)).Host;

        Assert.DoesNotContain(host.Bytes!.Requests, sent => sent.Method == HttpMethod.Delete);
        Assert.Equal([TheOnlyCommand], CommandNames(host));
        Assert.All(
            Bodies(host),
            body => Assert.All(
                ComposedAdds.GrabbingCommandNames,
                grabbing => Assert.DoesNotContain(grabbing, body, StringComparison.Ordinal)));
    }

    // A file sent with a quality nobody stated would be recorded at that quality. Counting it as
    // refused would claim the instance declined something it was never sent.
    [Fact]
    public async Task AFileTheInstanceReadNoQualityForIsNotSentAndNotCountedEitherWay()
    {
        var (driven, progress) = await RunOverAsync(Unreadable);
        await using var host = driven;

        Assert.Empty(Commands(host));
        Assert.Equal(
            (1d, "1 given a folder of their own, 2 linked, 0 recorded by Whisparr, 0 refused."),
            progress.Reports[^1]);
    }

    [Fact]
    public async Task TheHardLinkSettingBeingOffCostsOneSettingReadAndNothingElse()
    {
        var bytes = BodyRecordingHandler.Answering(HttpStatusCode.OK, CopiesInstead);
        await using var host = await MonitorHost.CreateAsync(bytes: bytes);
        var studioId = await host.SeedIdentifiedStudioAsync();
        await host.SeedStudioFileAsync(studioId, Later);

        var answered = await host.ReflectOwnedViewAsync("studio", studioId);

        Assert.Equal(ReflectOwnedSkipReason.HardLinksOff, answered.Skipped);
        Assert.Equal(
            [(HttpMethod.Get, "/api/v5/config/metadatasource"), (HttpMethod.Get, "/api/v5/config/mediamanagement")],
            bytes.Requests.Select(sent => (sent.Method, sent.Path)));
    }

    // Driven over an entity the instance already holds, which is the branch a profile or root-folder
    // read is pointless on and the one a careless add would still reach.
    [Fact]
    public async Task TheAutomaticRunAddsNoReadToTheClickThatStartsIt()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(RecordingWhisparrClient.SetStudioMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Answering(nameof(IWhisparrClient.RefreshCatalogueAsync), RecordingWhisparrClient.Json(201, "{}"));
        host.Client
            .AnsweringThatLinkingLinksInPlace()
            .AnsweringThatNamesAreLeftAlone()
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(200, """{"id":9,"monitored":false,"afterDate":"2026-09-03"}"""),
                RecordingWhisparrClient.Json(200, """{"id":9,"monitored":true,"afterDate":"2026-09-03"}"""));
        var studioId = await host.SeedIdentifiedStudioAsync();
        await host.SeedStudioFileAsync(studioId, Later);

        Assert.Equal(MonitorRefusalKind.None, (await host.MonitorAsync(studioId)).Refusal);

        Assert.Single(host.Jobs.Enqueued);
        Assert.All(
            new[]
            {
                nameof(IWhisparrClient.ReadQualityProfilesAsync),
                nameof(IWhisparrClient.ReadRootFoldersAsync),
                nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
                nameof(IWhisparrClient.AttachOwnedFilesAsync),
            },
            verb => Assert.DoesNotContain(verb, host.Client.Verbs));
    }

    // The answers are keyed on the path each read asks for rather than on call order, so a read
    // added to the run does not hand one call's answer to another. The instance holds the scene at
    // the folder the run builds for it, so nothing is moved.
    private static async Task<(MonitorHost Host, RecordingJobProgress Progress)> RunOverAsync(
        string fileReading)
    {
        var mount = "{}";
        var heldAt = TreePathGuard.EntityFolderIn(TreePathGuard.TreeRootUnder("/library")!, Scene);
        var bytes = BodyRecordingHandler.AnsweringEach((method, path) => (
            HttpStatusCode.OK,
            path switch
            {
                var setting when setting.EndsWith("/config/mediamanagement", StringComparison.Ordinal)
                    => LinksIntoPlace,
                var naming when naming.EndsWith("/config/naming", StringComparison.Ordinal)
                    => RecordingWhisparrClient.LeavesNamesAlone,
                var roots when roots.EndsWith("/rootfolder", StringComparison.Ordinal)
                    => """[{"id":1,"path":"/library","accessible":true}]""",
                var probe when probe.EndsWith("/filesystem", StringComparison.Ordinal) => mount,
                var studio when studio.Contains("/studio/", StringComparison.Ordinal)
                    => MonitorHost.AddedStudio,
                var commands when commands.EndsWith("/command", StringComparison.Ordinal)
                    && method == HttpMethod.Get => "[]",
                var scene when scene.EndsWith("/movie", StringComparison.Ordinal)
                    => $$"""[{"id":31,"monitored":true,"path":"{{heldAt}}"}]""",
                var file when file.EndsWith("/manualimport", StringComparison.Ordinal) => fileReading,
                _ => "{}",
            }));

        var host = await MonitorHost.CreateAsync(
            bytes: bytes,
            libraryConfig: new CoveConfiguration { CovePaths = [new CovePath { Path = "/library" }] });
        var studioId = await host.SeedIdentifiedStudioAsync();
        var videoId = await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, Scene);
        await host.SeedSceneFileAsync(videoId, Later);
        await host.SeedSceneFileAsync(videoId, Earlier);
        mount = await host.SharedMountListingAsync();

        var answered = await host.ReflectOwnedViewAsync("studio", studioId);
        Assert.NotNull(answered.JobId);

        var progress = new RecordingJobProgress();
        await host.Jobs.RunLastAsync(progress, TestCt);
        return (host, progress);
    }

    private static List<string> Bodies(MonitorHost host)
        => [.. host.Bytes!.Requests.Select(sent => sent.Body).Where(body => body.Length > 0)];

    private static List<JsonObject> Commands(MonitorHost host)
        => [.. Bodies(host)
            .Select(body => JsonNode.Parse(body) as JsonObject)
            .OfType<JsonObject>()
            .Where(body => body["name"] is not null)];

    private static List<string> CommandNames(MonitorHost host)
        => [.. Commands(host)
            .Select(body => (body["name"] as JsonValue)?.GetValue<string>())
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    private static List<string> ImportModes(MonitorHost host)
        => [.. Commands(host)
            .Select(body => (body["importMode"] as JsonValue)?.GetValue<string>())
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];
}
