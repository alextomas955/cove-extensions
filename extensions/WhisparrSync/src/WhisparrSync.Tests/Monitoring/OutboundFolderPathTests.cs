using Cove.Core.Interfaces;
using WhisparrSync.Linking;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// Handing the library's own root spelling to a container that has no such drive produces an empty
// listing and a run reporting a clean zero, which no other assertion would catch.
public sealed class OutboundFolderPathTests
{
    // The same content under Cove's root and under the container's root.
    private const string CoveRoot = "G:/Downloads/P";

    private const string InstanceRoot = "/data";

    private const string Folder = CoveRoot + "/Blue Harbor";

    private const long SampleSize = 41;

    private const string LinksIntoPlace = """{"copyUsingHardlinks":true}""";

    private const string Scene = "023bacff-8d1d-4f27-bac5-bdaf833f5616";

    // The scene's own folder in the tree, as the instance spells it. The instance holds the scene
    // there already, so the run sends no move.
    private static readonly string InstanceFolder = TreePathGuard.EntityFolderIn(
        TreePathGuard.TreeRootUnder(CoveRoot)!, Scene)!.Replace(CoveRoot, InstanceRoot, StringComparison.Ordinal);

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheFileReadCarriesTheInstancesOwnPath()
    {
        var (host, _) = await RunAsync();
        await using var driven = host;

        var read = Assert.Single(
            host.Bytes!.Requests,
            sent => sent.Path.EndsWith("/manualimport", StringComparison.Ordinal));

        Assert.Contains("\"path\":\"" + InstanceFolder + "/", read.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("Downloads", read.Body, StringComparison.OrdinalIgnoreCase);

        var probe = host.Bytes.Requests.FindIndex(
            sent => sent.Path.EndsWith("/filesystem", StringComparison.Ordinal));
        Assert.True(probe >= 0);
        Assert.True(host.Bytes.Requests.IndexOf(read) > probe);
    }

    // The instance answers an empty directory, which is what a real container answers for a path it
    // has no counterpart for.
    [Fact]
    public async Task AFolderWhoseRootAgreesOnNothingNeverReachesTheFileRead()
    {
        var (host, _) = await RunAsync(probeHoldsTheSample: false);
        await using var driven = host;

        Assert.DoesNotContain(
            host.Bytes!.Targets, sent => sent.Contains("manualimport", StringComparison.Ordinal));
    }

    private static async Task<(MonitorHost Host, RecordingJobProgress Progress)> RunAsync(
        bool probeHoldsTheSample = true)
    {
        // The listing is composed from the file the library seeded, so the probe is answered about
        // the path the product asked about rather than one this fixture guessed.
        var empty = """{"parent":"/data/","directories":[],"files":[]}""";
        var listing = new[] { empty };

        var bytes = BodyRecordingHandler.AnsweringByPath(path => path switch
        {
            var route when route.EndsWith("/config/mediamanagement", StringComparison.Ordinal)
                => LinksIntoPlace,
            var route when route.EndsWith("/config/naming", StringComparison.Ordinal)
                => RecordingWhisparrClient.LeavesNamesAlone,
            var route when route.EndsWith("/rootfolder", StringComparison.Ordinal)
                => $$"""[{"id":1,"path":"{{InstanceRoot}}","accessible":true}]""",
            var route when route.EndsWith("/filesystem", StringComparison.Ordinal) => listing[0],
            var route when route.Contains("/studio/", StringComparison.Ordinal) => MonitorHost.AddedStudio,
            var route when route.EndsWith("/command", StringComparison.Ordinal) => "[]",
            var route when route.EndsWith("/movie", StringComparison.Ordinal)
                => $$"""[{"id":31,"monitored":true,"path":"{{InstanceFolder}}"}]""",
            var route when route.EndsWith("/manualimport", StringComparison.Ordinal) => "[]",
            _ => "{}",
        });

        var host = await MonitorHost.CreateAsync(
            bytes: bytes,
            libraryConfig: new CoveConfiguration { CovePaths = [new CovePath { Path = CoveRoot }] });

        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
        var videoId = await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, Scene);
        var seeded = await host.SeedSceneFileAsync(videoId, Folder);

        if (probeHoldsTheSample)
        {
            var onInstance = seeded.Replace(CoveRoot, InstanceRoot, StringComparison.Ordinal);
            listing[0] = $$"""
                {"parent":"{{InstanceRoot}}/","directories":[],
                 "files":[{"path":"{{onInstance}}","size":{{SampleSize}}}]}
                """;
        }

        var answered = await host.ReflectOwnedViewAsync("studio", studioId);
        Assert.NotNull(answered.JobId);

        var progress = new RecordingJobProgress();
        await host.Jobs.RunLastAsync(progress, TestCt);
        return (host, progress);
    }
}
