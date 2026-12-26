using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Setup;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Setup;

// Whisparr replaces a whole settings resource on a write, so what a write leaves out is lost here as
// it is there.
public sealed class WhisparrRenamingTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task WithRenamerOnTheSettingsThatWereOnAreTurnedOffAndNothingElseChanges(
        bool movies, bool scenes)
    {
        await using var host = await StartAsync(movies, scenes);
        var before = host.Whisparr.Naming.DeepClone();

        await SettleAsync(host);

        Assert.Equal(new RenamingFlags(false, false), Flags(host));
        SetNaming(host, movies, scenes);
        Assert.True(JsonNode.DeepEquals(before, host.Whisparr.Naming), host.Whisparr.Naming.ToJsonString());
        Assert.Single(host.Whisparr.Writes);
        Assert.Equal(new RenamingTurnedOff { Movies = movies, Scenes = scenes }, await RecordedAsync(host));
        Assert.Equal(LogLevel.Information, Assert.Single(host.Log.Lines).Level);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithRenamerOnTheFolderRenameIsTurnedOffAndNothingElseChanges(bool scenes)
    {
        await using var host = await StartAsync(scenes: scenes, folders: true);
        var before = host.Whisparr.MediaManagement.DeepClone();

        await SettleAsync(host);

        Assert.False(FoldersOn(host));
        host.Whisparr.MediaManagement["autoRenameFolders"] = true;
        Assert.True(
            JsonNode.DeepEquals(before, host.Whisparr.MediaManagement),
            host.Whisparr.MediaManagement.ToJsonString());
        Assert.False(Flags(host).Any);
        Assert.Equal(new RenamingTurnedOff { Scenes = scenes, Folders = true }, await RecordedAsync(host));
    }

    // Setup fails while the setting is on, with or without Renamer, so an offer to turn it back on
    // would break the setup.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARenamerTurnedOffNeverOffersTheFolderRenameBack(bool scenes)
    {
        await using var host = await StartAsync(scenes: scenes, folders: true);
        await SettleAsync(host);
        await host.Renamer.DisableAsync();

        Assert.Equal(
            scenes ? RenamingActionOutcome.Done : RenamingActionOutcome.NothingTurnedOff,
            (await ActAsync(host, "turnBackOn")).Outcome);
        await SettleAsync(host);

        Assert.False(FoldersOn(host));
        Assert.Equal(scenes, Flags(host).Scenes);
        Assert.Null(await RecordedAsync(host));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithRenamerNotActiveWhisparrIsNotAsked(bool installed)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        SetNaming(host, movies: true, scenes: true);
        if (installed)
        {
            host.Renamer.Install();
            await host.Renamer.DisableAsync();
        }

        await SettleAsync(host);

        Assert.Empty(host.Whisparr.Requests);
        Assert.Null(await RecordedAsync(host));
    }

    [Fact]
    public async Task WithACoveThatCannotSayWhetherRenamerIsActiveWhisparrIsNotAsked()
    {
        await using var host = await WhisparrSyncHost.StartAsync(alsoReplacing: services => services.Replace(
            ServiceDescriptor.Singleton(new RenamerPresence(new ServiceCollection().BuildServiceProvider()))));
        SetNaming(host, movies: true, scenes: true);

        await SettleAsync(host);

        Assert.Empty(host.Whisparr.Requests);
        Assert.Null(await RecordedAsync(host));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARefusedWriteIsContainedWithOneLineAndRecordsNothing(bool scenes)
    {
        await using var host = await StartAsync(scenes: scenes, folders: !scenes);
        host.Whisparr.Answering = Refusing("config/");

        await SettleAsync(host);

        Assert.Equal(scenes, Flags(host).Scenes);
        Assert.Equal(!scenes, FoldersOn(host));
        Assert.Null(await RecordedAsync(host));
        Assert.Equal(LogLevel.Warning, Assert.Single(host.Log.Lines).Level);
    }

    // Whisparr checks each resource on its own, so a recycle bin folder that is gone refuses one write
    // and not the other.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARefusalOfOneChangeLeavesTheOtherMadeAndRecorded(bool refusesNaming)
    {
        await using var host = await StartAsync(scenes: true, folders: true);
        host.Whisparr.Answering = Refusing(refusesNaming ? "config/naming" : "config/mediamanagement");

        await SettleAsync(host);

        Assert.Equal(refusesNaming, Flags(host).Scenes);
        Assert.Equal(!refusesNaming, FoldersOn(host));
        Assert.Equal(
            new RenamingTurnedOff { Scenes = !refusesNaming, Folders = refusesNaming },
            await RecordedAsync(host));
    }

    // Whisparr may have taken the write, so the record stands. Without it the person would never be
    // told that Cove turned their setting off.
    [Theory]
    [InlineData(NotTaken.FailsWhileAnswering)]
    [InlineData(NotTaken.DropsTheConnection)]
    public async Task AWriteWithNoAnswerFromWhisparrStaysRecorded(NotTaken how)
    {
        await using var host = await StartAsync(scenes: true);
        Failing(host, how);

        await SettleAsync(host);

        Assert.False(Flags(host).Scenes);
        Assert.Equal(new RenamingTurnedOff { Scenes = true }, await RecordedAsync(host));
        Assert.Equal(LogLevel.Warning, Assert.Single(host.Log.Lines).Level);
    }

    // The record belongs to the instance the request goes to. A record written against another
    // address would offer that one a change Cove never made to it.
    [Fact]
    public async Task AnAddressSavedWhileWhisparrAnswersStopsTheWrite()
    {
        await using var host = await StartAsync(scenes: true);
        host.Whisparr.Arriving = _ => host.MoveConnectionAsync("http://elsewhere:6969");

        await SettleAsync(host);

        Assert.All(host.Whisparr.Requests, sent => Assert.Equal(HttpMethod.Get, sent.Method));
        Assert.Null(await RecordedAsync(host));
    }

    [Fact]
    public async Task ASettingTurnedOnAgainBesideRenamerIsTurnedOffAgainAndToldAgain()
    {
        await using var host = await StartAsync(movies: true);
        await SettleAsync(host);
        await ActAsync(host, "acknowledge");
        Assert.Equal(
            new RenamingTurnedOff { Movies = true, Acknowledged = true }, await RecordedAsync(host));

        SetNaming(host, movies: false, scenes: true);
        await SettleAsync(host);

        Assert.Equal(new RenamingFlags(false, false), Flags(host));
        Assert.Equal(new RenamingTurnedOff { Movies = true, Scenes = true }, await RecordedAsync(host));
    }

    [Fact]
    public async Task ARenamerTurnedOffSwitchesNothingBackAndOffersAnAcknowledgedChangeAgain()
    {
        await using var host = await StartAsync(scenes: true);
        await SettleAsync(host);
        Assert.True((await ActAsync(host, "acknowledge")).Renaming.Acknowledged);

        Assert.Equal(RenamingActionOutcome.RenamerActive, (await ActAsync(host, "leaveOff")).Outcome);
        Assert.NotNull(await RecordedAsync(host));

        await host.Renamer.DisableAsync();
        await SettleAsync(host);

        Assert.False(Flags(host).Scenes);
        Assert.Equal(
            new WhisparrRenamingView(false, false, true, false, Acknowledged: false),
            (await host.GetAsync<SetupCheckView>("setup")).Renaming);

        // Leaving it off is the person's answer, so it is not offered a second time.
        Assert.Equal(new RenamingActionResult(RenamingActionOutcome.Done, NothingToOffer), await ActAsync(host, "leaveOff"));
        Assert.Null(await RecordedAsync(host));

        // Another window can still show the offer.
        Assert.Equal(RenamingActionOutcome.NothingTurnedOff, (await ActAsync(host, "turnBackOn")).Outcome);
        Assert.Equal(RenamingActionOutcome.NothingTurnedOff, (await ActAsync(host, "leaveOff")).Outcome);
        Assert.Single(host.Whisparr.Writes);
    }

    // The page can still show Renamer as on when the person dismisses the notice.
    [Fact]
    public async Task DismissingTheNoticeAfterRenamerWentOffKeepsTheOffer()
    {
        await using var host = await StartAsync(scenes: true);
        await SettleAsync(host);
        await host.Renamer.DisableAsync();

        var answered = await ActAsync(host, "acknowledge");

        Assert.Equal(
            new RenamingActionResult(
                RenamingActionOutcome.Done, new WhisparrRenamingView(false, false, true, false, false)),
            answered);
        Assert.True(await RecordedAsync(host) is { Scenes: true });
    }

    [Fact]
    public async Task RenamingThePersonTurnedOnAgainThemselvesIsForgotten()
    {
        await using var host = await StartAsync(scenes: true);
        await SettleAsync(host);
        await host.Renamer.DisableAsync();

        SetNaming(host, movies: false, scenes: true);
        await SettleAsync(host);

        Assert.True(Flags(host).Scenes);
        Assert.Null(await RecordedAsync(host));
        Assert.Single(host.Whisparr.Writes);
    }

    [Fact]
    public async Task TurningBackOnRestoresExactlyWhatCoveTurnedOffAndOnlyWithoutRenamer()
    {
        await using var host = await StartAsync(scenes: true);
        var before = host.Whisparr.Naming.DeepClone();
        await SettleAsync(host);

        Assert.Equal(RenamingActionOutcome.RenamerActive, (await ActAsync(host, "turnBackOn")).Outcome);
        Assert.False(Flags(host).Scenes);

        await host.Renamer.DisableAsync();

        Assert.Equal(new RenamingActionResult(RenamingActionOutcome.Done, NothingToOffer), await ActAsync(host, "turnBackOn"));
        Assert.True(JsonNode.DeepEquals(before, host.Whisparr.Naming), host.Whisparr.Naming.ToJsonString());
        Assert.Null(await RecordedAsync(host));
    }

    [Theory]
    [InlineData(NotTaken.RefusesTheWrite, RenamingActionOutcome.Refused, 2)]
    [InlineData(NotTaken.HasNoReadableNaming, RenamingActionOutcome.Refused, 1)]
    [InlineData(NotTaken.FailsWhileAnswering, RenamingActionOutcome.NotAnswered, 2)]
    [InlineData(NotTaken.DropsTheConnection, RenamingActionOutcome.NotAnswered, 2)]
    public async Task AWhisparrThatDoesNotSayItTurnedBackOnKeepsTheOffer(
        NotTaken how, RenamingActionOutcome outcome, int writes)
    {
        await using var host = await StartAsync(scenes: true);
        await SettleAsync(host);
        await host.Renamer.DisableAsync();
        var logged = host.Log.Lines.Count;
        Failing(host, how);

        var answered = await ActAsync(host, "turnBackOn");

        Assert.Equal(outcome, answered.Outcome);
        Assert.True(answered.Renaming.RenameScenesTurnedOff);
        Assert.Equal(new RenamingTurnedOff { Scenes = true }, await RecordedAsync(host));
        Assert.Equal(LogLevel.Warning, Assert.Single(host.Log.Lines.Skip(logged)).Level);
        Assert.Equal(writes, host.Whisparr.Writes.Count);
    }

    public enum NotTaken
    {
        RefusesTheWrite,
        HasNoReadableNaming,
        FailsWhileAnswering,
        DropsTheConnection,
    }

    // A held reading still warns about the settings the worker just turned off.
    [Fact]
    public async Task AWriteOfTheWorkerDropsTheHeldSetupReading()
    {
        await using var host = await WhisparrSyncHost.StartAsync(clock: new MovableClock(DateTimeOffset.UtcNow));
        SetNaming(host, movies: false, scenes: true);
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        host.Renamer.Install();
        await host.GetAsync<SetupCheckView>("setup");
        host.Whisparr.Forget();

        await worker.WakeAsync();
        await host.GetAsync<SetupCheckView>("setup");

        Assert.False(Flags(host).Any);
        Assert.Single(host.Whisparr.Requests, sent => sent.Is(HttpMethod.Get, "system/status"));
    }

    private static readonly WhisparrRenamingView NothingToOffer = new(false, false, false, false, false);

    // Beside an active Renamer, over an instance with these settings on.
    private static async Task<WhisparrSyncHost> StartAsync(
        bool movies = false, bool scenes = false, bool folders = false)
    {
        var host = await WhisparrSyncHost.StartAsync();
        host.Renamer.Install();
        SetNaming(host, movies, scenes);
        host.Whisparr.MediaManagement["autoRenameFolders"] = folders;

        // Members no build this product knows declares.
        host.Whisparr.Naming["laterFormat"] = new JsonObject { ["kept"] = "{Scene Title}" };
        host.Whisparr.MediaManagement["laterFormat"] = "kept";
        return host;
    }

    // A save of the connection asks Whisparr for nothing but the settings that rename files.
    private static async Task SettleAsync(WhisparrSyncHost host)
        => await host.PutAsync<WhisparrSyncSettingsSaveResult>(
            "settings", new { connection = new { address = WhisparrDouble.Address } });

    private static Task<RenamingActionResult> ActAsync(WhisparrSyncHost host, string action)
        => host.PostAsync<RenamingActionResult>("setup/renaming", new { action });

    private static async Task<RenamingTurnedOff?> RecordedAsync(WhisparrSyncHost host)
        => (await host.StoredOptionsAsync()).Connection?.RenamingTurnedOff;

    private static void SetNaming(WhisparrSyncHost host, bool movies, bool scenes)
    {
        host.Whisparr.Naming["renameMovies"] = movies;
        host.Whisparr.Naming["renameScenes"] = scenes;
    }

    private static RenamingFlags Flags(WhisparrSyncHost host)
        => RenamingFlags.In(host.Whisparr.Naming.ToJsonString())!.Value;

    private static bool FoldersOn(WhisparrSyncHost host)
        => host.Whisparr.MediaManagement["autoRenameFolders"]!.GetValue<bool>();

    private static void Failing(WhisparrSyncHost host, NotTaken how)
    {
        switch (how)
        {
            case NotTaken.RefusesTheWrite:
                host.Whisparr.Answering = Refusing("config/");
                break;
            case NotTaken.HasNoReadableNaming:
                host.Whisparr.Naming.Clear();
                break;
            case NotTaken.FailsWhileAnswering:
                host.Whisparr.AnsweringAfter = sent => sent.Method == HttpMethod.Put
                    ? new HttpResponseMessage(HttpStatusCode.BadGateway)
                    : null;
                break;
            default:
                host.Whisparr.AnsweringAfter = sent => sent.Method == HttpMethod.Put
                    ? WhisparrDouble.CutShort()
                    : null;
                break;
        }
    }

    // An instance whose stored formats no longer validate.
    private static Func<SentRequest, HttpResponseMessage?> Refusing(string routes)
        => sent => sent.Method == HttpMethod.Put && sent.Route.StartsWith(routes, StringComparison.Ordinal)
            ? WhisparrDouble.Json(HttpStatusCode.BadRequest, """[{"propertyName":"StandardSceneFormat"}]""")
            : null;
}
