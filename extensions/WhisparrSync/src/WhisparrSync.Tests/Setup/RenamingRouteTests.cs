using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Setup;

public sealed class RenamingRouteTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Every page asks these two routes, and a write there would let any viewer change Whisparr.
    [Fact]
    public async Task ReadingTheSetupChangesNothingInWhisparr()
    {
        await using var host = await StartAsync(scenes: true);
        host.Renamer.Install();

        var read = await host.GetAsync<SetupCheckView>("setup");

        Assert.Equal(
            SetupFailureReason.RenamingOn,
            read.Items.Single(item => item.Kind is SetupCheckKind.Renaming).Reason);
        await host.PostAsync<SetupCheckView>("setup/read-again");

        Assert.Empty(host.Whisparr.Writes);
    }

    // The second reading is taken only where the first is out of date.
    [Theory]
    [InlineData(true, false, 2)]
    [InlineData(false, true, 2)]
    [InlineData(false, false, 1)]
    public async Task ACheckAskedForByAPersonWhoMayConfigureTurnsRenamingOffAndSaysSo(
        bool scenes, bool folders, int readings)
    {
        await using var host = await StartAsync(scenes: scenes, folders: folders);
        host.Renamer.Install();

        var view = await host.PostAsync<SetupCheckView>("setup/check");

        Assert.False(host.Whisparr.Naming["renameScenes"]!.GetValue<bool>());
        Assert.False(host.Whisparr.MediaManagement["autoRenameFolders"]!.GetValue<bool>());
        Assert.Equal(new WhisparrRenamingView(true, false, scenes, folders, false), view.Renaming);
        Assert.Equal(
            SetupCheckState.Passed,
            view.Items.Single(item => item.Kind is SetupCheckKind.Renaming).State);
        Assert.Equal(
            readings, host.Whisparr.Requests.Count(sent => sent.Is(HttpMethod.Get, "system/status")));
    }

    // One of two changes that was made is enough to put the first reading out of date.
    [Theory]
    [InlineData("config/naming")]
    [InlineData("config/mediamanagement")]
    public async Task ACheckThatTurnedOffOneOfTwoSettingsSaysWhichOneIsStillOn(string refused)
    {
        await using var host = await StartAsync(scenes: true, folders: true);
        host.Renamer.Install();
        host.Whisparr.Answering = sent =>
            sent.Method == HttpMethod.Put && sent.Route.StartsWith(refused, StringComparison.Ordinal)
                ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]")
                : null;

        var view = await host.PostAsync<SetupCheckView>("setup/check");

        var namingRefused = refused == "config/naming";
        Assert.Equal(new WhisparrRenamingView(true, false, !namingRefused, namingRefused, false), view.Renaming);
        Assert.Equal(
            namingRefused ? SetupFailureReason.RenamingOn : SetupFailureReason.RenameFoldersOn,
            view.Items.Single(item => item.Kind is SetupCheckKind.Renaming).Reason);
    }

    // Anything asked after the connection check takes a whole request timeout of its own.
    [Fact]
    public async Task ACheckOfAWhisparrThatDoesNotAnswerAsksNothingAfterTheConnection()
    {
        await using var host = await StartAsync(scenes: true);
        host.Renamer.Install();
        host.Whisparr.Unreachable = true;

        var view = await host.PostAsync<SetupCheckView>("setup/check");

        Assert.Equal(SetupFailureReason.Unreachable, view.Items[0].Reason);
        Assert.All(host.Whisparr.Requests, sent => Assert.True(sent.Is(HttpMethod.Get, "system/status")));
    }

    [Fact]
    public async Task ThePersonAcknowledgesTheChangeAndTurnsItBackOnOnceRenamerIsOff()
    {
        await using var host = await StartAsync(movies: true);
        host.Renamer.Install();
        await host.PostAsync<SetupCheckView>("setup/check");

        Assert.Equal(
            """{"outcome":"done","renaming":{"renamerActive":true,"renameMoviesTurnedOff":true,"renameScenesTurnedOff":false,"renameFoldersTurnedOff":false,"acknowledged":true}}""",
            await ActAsync(host, "acknowledge"));
        Assert.True((await host.GetAsync<SetupCheckView>("setup")).Renaming.Acknowledged);
        Assert.Equal(
            """{"outcome":"renamerActive","renaming":{"renamerActive":true,"renameMoviesTurnedOff":true,"renameScenesTurnedOff":false,"renameFoldersTurnedOff":false,"acknowledged":true}}""",
            await ActAsync(host, "turnBackOn"));

        await host.Renamer.DisableAsync();
        Assert.Equal(
            """{"outcome":"done","renaming":{"renamerActive":false,"renameMoviesTurnedOff":false,"renameScenesTurnedOff":false,"renameFoldersTurnedOff":false,"acknowledged":false}}""",
            await ActAsync(host, "turnBackOn"));
        Assert.True(host.Whisparr.Naming["renameMovies"]!.GetValue<bool>());
        Assert.False(host.Whisparr.Naming["renameScenes"]!.GetValue<bool>());
    }

    // The two settings fail setup with or without Renamer, so a user without it needs them too.
    [Theory]
    [InlineData("renameFolders", "autoRenameFolders", false)]
    [InlineData("hardLinks", "copyUsingHardlinks", true)]
    public async Task ASettingThatFailsSetupIsChangedAndNothingElseIs(
        string setting, string member, bool enabled)
    {
        await using var host = await StartAsync(scenes: true);
        host.Whisparr.MediaManagement[member] = !enabled;
        host.Whisparr.MediaManagement["laterSetting"] = "kept";
        var before = host.Whisparr.MediaManagement.DeepClone();

        Assert.Equal("""{"outcome":"done"}""", await ChangeAsync(host, setting));

        Assert.Equal(enabled, host.Whisparr.MediaManagement[member]!.GetValue<bool>());
        host.Whisparr.MediaManagement[member] = !enabled;
        Assert.True(
            JsonNode.DeepEquals(before, host.Whisparr.MediaManagement),
            host.Whisparr.MediaManagement.ToJsonString());
        Assert.True(host.Whisparr.Naming["renameScenes"]!.GetValue<bool>());
    }

    [Fact]
    public async Task TheScenesOfAStudioShareAFolderAfterTheChangeAndNothingElseIsChanged()
    {
        await using var host = await StartAsync();
        host.Whisparr.Naming["laterSetting"] = "kept";
        host.Whisparr.Naming["sceneFolderFormat"] = "scenes/{Studio CleanTitle}/{Scene CleanTitle}";
        var expected = host.Whisparr.Naming.DeepClone();
        expected["sceneFolderFormat"] = "scenes/{Studio CleanTitle}";

        Assert.Equal("""{"outcome":"done"}""", await ChangeAsync(host, "sceneFolders"));

        Assert.True(
            JsonNode.DeepEquals(expected, host.Whisparr.Naming), host.Whisparr.Naming.ToJsonString());
    }

    [Fact]
    public async Task SearchByTitleIsTurnedOnBesideTheOtherSearchesAndNothingElseIsChanged()
    {
        await using var host = await StartAsync();
        host.Whisparr.IndexerSettings["laterSetting"] = "kept";
        var expected = host.Whisparr.IndexerSettings.DeepClone();
        expected["searchTitleOnly"] = true;

        Assert.Equal("""{"outcome":"done"}""", await ChangeAsync(host, "titleSearch"));

        Assert.True(
            JsonNode.DeepEquals(expected, host.Whisparr.IndexerSettings),
            host.Whisparr.IndexerSettings.ToJsonString());
        Assert.Equal(["PUT config/indexer"], host.Whisparr.Writes.Select(sent => sent.ToString()));
    }

    // Whisparr can answer that it took a change and keep its settings.
    [Fact]
    public async Task ATitleSearchThatWhisparrKeepsOffIsNotReportedAsDone()
    {
        await using var host = await StartAsync();
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Put, "config/indexer")
            ? WhisparrDouble.Json(HttpStatusCode.Accepted, "{}")
            : null;

        Assert.Equal("""{"outcome":"refused"}""", await ChangeAsync(host, "titleSearch"));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "refused")]
    [InlineData(HttpStatusCode.BadGateway, "notAnswered")]
    public async Task ASettingWhisparrDoesNotSayItChangedIsNotReportedAsDone(
        HttpStatusCode status, string outcome)
    {
        await using var host = await StartAsync(folders: true);
        host.Whisparr.AnsweringAfter = sent => sent.Method == HttpMethod.Put
            ? WhisparrDouble.Json(status, """[{"propertyName":"RecycleBin"}]""")
            : null;

        Assert.Equal($$"""{"outcome":"{{outcome}}"}""", await ChangeAsync(host, "renameFolders"));
    }

    // The write was accepted. An answer that does not name the setting does not say that it was kept.
    [Theory]
    [InlineData("renameFolders", """{"copyUsingHardlinks":true}""")]
    [InlineData("hardLinks", """{"autoRenameFolders":false}""")]
    public async Task AnAcceptedChangeThatTheReadBackDoesNotNameIsDone(string setting, string readBack)
    {
        await using var host = await StartAsync(folders: true);
        host.Whisparr.AnswersAfterAWrite(
            "config/mediamanagement", () => WhisparrDouble.Json(HttpStatusCode.OK, readBack));

        Assert.Equal("""{"outcome":"done"}""", await ChangeAsync(host, setting));
    }

    // Whisparr takes these settings as one whole. A change that read them before the other was written
    // would send the other's old value back.
    [Fact]
    public async Task TwoSettingsChangedAtOnceBothStand()
    {
        await using var host = await StartAsync(folders: true);
        host.Whisparr.MediaManagement["copyUsingHardlinks"] = false;
        Task<string>? other = null;
        host.Whisparr.Arriving = async sent =>
        {
            if (other is null && sent.Is(HttpMethod.Put, "config/mediamanagement"))
            {
                other = ChangeAsync(host, "hardLinks");
                await Task.WhenAny(other, Task.Delay(TimeSpan.FromSeconds(1), Ct));
            }
        };

        await ChangeAsync(host, "renameFolders");
        await other!;

        Assert.False(host.Whisparr.MediaManagement["autoRenameFolders"]!.GetValue<bool>());
        Assert.True(host.Whisparr.MediaManagement["copyUsingHardlinks"]!.GetValue<bool>());
    }

    [Fact]
    public async Task SavingTheConnectionTurnsRenamingOffAndSavingAnotherSettingAsksNothing()
    {
        await using var host = await StartAsync(scenes: true);
        host.Renamer.Install();

        await host.PutAsync<WhisparrSyncSettingsSaveResult>("settings", new { newVideoBehavior = "link" });
        Assert.Empty(host.Whisparr.Requests);

        await host.PutAsync<WhisparrSyncSettingsSaveResult>(
            "settings",
            new
            {
                connection = new
                {
                    address = WhisparrDouble.Address,
                    keyWrite = "replace",
                    apiKey = WhisparrDouble.ApiKey,
                },
            });
        Assert.False(host.Whisparr.Naming["renameScenes"]!.GetValue<bool>());
    }

    // Renamer is installed by the case, after the settings it is to find are in place.
    private static async Task<WhisparrSyncHost> StartAsync(
        bool movies = false, bool scenes = false, bool folders = false)
    {
        var host = await WhisparrSyncHost.StartAsync();
        host.Whisparr.Naming["renameMovies"] = movies;
        host.Whisparr.Naming["renameScenes"] = scenes;
        host.Whisparr.MediaManagement["autoRenameFolders"] = folders;
        return host;
    }

    private static Task<string> ActAsync(WhisparrSyncHost host, string action)
        => TextAsync(host, "setup/renaming", new { action });

    private static Task<string> ChangeAsync(WhisparrSyncHost host, string setting)
        => TextAsync(host, "setup/setting", new { setting });

    private static async Task<string> TextAsync(WhisparrSyncHost host, string below, object body)
        => await (await host.Http.PostAsJsonAsync(host.Route(below), body, Ct)).Content.ReadAsStringAsync(Ct);
}
