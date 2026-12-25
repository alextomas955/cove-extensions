using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Setup;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Setup;

// Over the shipped seam and an instance that replaces a whole settings resource on a write, so what a
// write leaves out is lost here as it is in Whisparr.
public sealed class WhisparrRenamingTests : IDisposable
{
    private const string Address = "http://whisparr:6969";

    private readonly ExtensionTables _tables =
        new ExtensionTables().Holding(Address, TestWhisparrClient.ApiKey);

    private readonly OptionsWriteGate _gate = new(NullLogger<OptionsWriteGate>.Instance);

    private readonly OptionsStore _options = new(new FakeStore(), NullLogger.Instance);

    private readonly CapturingLogger<WhisparrRenamingTests> _log = new();

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _gate.Dispose();
        _tables.Dispose();
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task WithRenamerOnTheSettingsThatWereOnAreTurnedOffAndNothingElseChanges(
        bool movies, bool scenes)
    {
        var instance = new NamingInstance(movies, scenes);
        var before = instance.Naming.DeepClone();

        await Over(instance, RenamerHost.WithRenamer().Presence).SettleAsync(TestCt);

        Assert.Equal(new RenamingFlags(false, false), instance.Flags);
        instance.Person(movies, scenes);
        Assert.True(JsonNode.DeepEquals(before, instance.Naming), instance.Naming.ToJsonString());
        Assert.Single(instance.Writes);
        Assert.Equal(new RenamingTurnedOff { Movies = movies, Scenes = scenes }, await RecordedAsync());
        Assert.Equal(LogLevel.Information, Assert.Single(_log.Entries).Level);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithRenamerOnTheFolderRenameIsTurnedOffAndNothingElseChanges(bool scenes)
    {
        var instance = new NamingInstance(scenes: scenes, folders: true);
        var before = instance.MediaManagement.DeepClone();

        Assert.True(await Over(instance, RenamerHost.WithRenamer().Presence).SettleAsync(TestCt));

        Assert.False(instance.FoldersOn);
        instance.MediaManagement["autoRenameFolders"] = true;
        Assert.True(
            JsonNode.DeepEquals(before, instance.MediaManagement), instance.MediaManagement.ToJsonString());
        Assert.False(instance.Flags.Any);
        Assert.Equal(new RenamingTurnedOff { Scenes = scenes, Folders = true }, await RecordedAsync());
    }

    // Setup fails while the setting is on, with or without Renamer, so an offer to turn it back on
    // would break the setup.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARenamerTurnedOffNeverOffersTheFolderRenameBack(bool scenes)
    {
        var instance = new NamingInstance(scenes: scenes, folders: true);
        var renamer = RenamerHost.WithRenamer();
        var renaming = Over(instance, renamer.Presence);
        await renaming.SettleAsync(TestCt);
        await renamer.DisableAsync();

        Assert.Equal(
            scenes ? RenamingActionOutcome.Done : RenamingActionOutcome.NothingTurnedOff,
            (await renaming.TurnBackOnAsync(TestCt)).Outcome);
        await renaming.SettleAsync(TestCt);

        Assert.False(instance.FoldersOn);
        Assert.Equal(scenes, instance.Flags.Scenes);
        Assert.Null(await RecordedAsync());
    }

    [Theory]
    [InlineData(RenamerState.Absent)]
    [InlineData(RenamerState.Disabled)]
    [InlineData(RenamerState.Unresolvable)]
    public async Task WithRenamerNotActiveWhisparrIsNotAsked(RenamerState state)
    {
        var instance = new NamingInstance(movies: true, scenes: true);

        await Over(instance, await RenamerHost.PresenceAsync(state)).SettleAsync(TestCt);

        Assert.Empty(instance.Handler.Requests);
        Assert.Null(await RecordedAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARefusedWriteIsContainedWithOneLineAndRecordsNothing(bool scenes)
    {
        var instance = new NamingInstance(scenes: scenes, folders: !scenes) { RefusesTheWrite = true };

        await Over(instance, RenamerHost.WithRenamer().Presence).SettleAsync(TestCt);

        Assert.Equal(scenes, instance.Flags.Scenes);
        Assert.Equal(!scenes, instance.FoldersOn);
        Assert.Null(await RecordedAsync());
        Assert.Equal(LogLevel.Warning, Assert.Single(_log.Entries).Level);
    }

    // Whisparr checks each resource on its own, so a recycle bin folder that is gone refuses one write
    // and not the other.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARefusalOfOneChangeLeavesTheOtherMadeAndRecorded(bool refusesNaming)
    {
        var instance = new NamingInstance(scenes: true, folders: true)
        {
            RefusesNaming = refusesNaming,
            RefusesMediaManagement = !refusesNaming,
        };

        Assert.True(await Over(instance, RenamerHost.WithRenamer().Presence).SettleAsync(TestCt));

        Assert.Equal(refusesNaming, instance.Flags.Scenes);
        Assert.Equal(!refusesNaming, instance.FoldersOn);
        Assert.Equal(
            new RenamingTurnedOff { Scenes = !refusesNaming, Folders = refusesNaming },
            await RecordedAsync());
    }

    // Whisparr may have taken the write, so the record stands. Without it the person would never be
    // told that Cove turned their setting off.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AWriteWithNoAnswerFromWhisparrStaysRecorded(bool cutShort)
    {
        var instance = new NamingInstance(scenes: true)
        {
            StopsAnsweringTheWrite = cutShort,
            FailsAfterTheWrite = !cutShort,
        };

        await Over(instance, RenamerHost.WithRenamer().Presence).SettleAsync(TestCt);

        Assert.False(instance.Flags.Scenes);
        Assert.Equal(new RenamingTurnedOff { Scenes = true }, await RecordedAsync());
        Assert.Equal(LogLevel.Warning, Assert.Single(_log.Entries).Level);
    }

    // The record belongs to the instance the request goes to. A record written against another
    // address would offer that one a change Cove never made to it.
    [Fact]
    public async Task AnAddressSavedWhileWhisparrAnswersStopsTheWrite()
    {
        var instance = new NamingInstance(scenes: true)
        {
            WhileAnswering = () => _tables.NewCredentials()
                .ApplyAsync(CredentialWrite.Keep, "http://elsewhere:6969", DateTimeOffset.UnixEpoch, TestCt)
                .GetAwaiter()
                .GetResult(),
        };

        await Over(instance, RenamerHost.WithRenamer().Presence).SettleAsync(TestCt);

        Assert.Empty(instance.Writes);
        Assert.Null(await RecordedAsync());
    }

    [Fact]
    public async Task ASettingTurnedOnAgainBesideRenamerIsTurnedOffAgainAndToldAgain()
    {
        var instance = new NamingInstance(movies: true);
        var renaming = Over(instance, RenamerHost.WithRenamer().Presence);
        await renaming.SettleAsync(TestCt);
        await renaming.AcknowledgeAsync(TestCt);
        Assert.Equal(
            new RenamingTurnedOff { Movies = true, Acknowledged = true }, await RecordedAsync());

        instance.Person(movies: false, scenes: true);
        await renaming.SettleAsync(TestCt);

        Assert.Equal(new RenamingFlags(false, false), instance.Flags);
        Assert.Equal(new RenamingTurnedOff { Movies = true, Scenes = true }, await RecordedAsync());
    }

    [Fact]
    public async Task ARenamerTurnedOffSwitchesNothingBackAndOffersAnAcknowledgedChangeAgain()
    {
        var instance = new NamingInstance(scenes: true);
        var renamer = RenamerHost.WithRenamer();
        var renaming = Over(instance, renamer.Presence);
        await renaming.SettleAsync(TestCt);
        Assert.True((await renaming.AcknowledgeAsync(TestCt)).Renaming.Acknowledged);

        Assert.Equal(RenamingActionOutcome.RenamerActive, (await renaming.LeaveOffAsync(TestCt)).Outcome);
        Assert.NotNull(await RecordedAsync());

        await renamer.DisableAsync();
        await renaming.SettleAsync(TestCt);

        Assert.False(instance.Flags.Scenes);
        Assert.Equal(
            new WhisparrRenamingView(false, false, true, false, Acknowledged: false),
            WhisparrRenamingView.From(
                renamer.Presence.IsActive(), await RecordedAsync(), instance.Naming.ToJsonString(), foldersOn: false));

        // Leaving it off is the person's answer, so it is not offered a second time.
        var left = await renaming.LeaveOffAsync(TestCt);

        Assert.Equal(
            new RenamingActionResult(
                RenamingActionOutcome.Done, new WhisparrRenamingView(false, false, false, false, false)),
            left);
        Assert.Null(await RecordedAsync());

        // Another window can still show the offer.
        Assert.Equal(
            RenamingActionOutcome.NothingTurnedOff, (await renaming.TurnBackOnAsync(TestCt)).Outcome);
        Assert.Equal(
            RenamingActionOutcome.NothingTurnedOff, (await renaming.LeaveOffAsync(TestCt)).Outcome);
        Assert.Single(instance.Writes);
    }

    // The page can still show Renamer as on when the person dismisses the notice.
    [Fact]
    public async Task DismissingTheNoticeAfterRenamerWentOffKeepsTheOffer()
    {
        var renamer = RenamerHost.WithRenamer();
        var renaming = Over(new NamingInstance(scenes: true), renamer.Presence);
        await renaming.SettleAsync(TestCt);
        await renamer.DisableAsync();

        var answered = await renaming.AcknowledgeAsync(TestCt);

        Assert.Equal(
            new RenamingActionResult(
                RenamingActionOutcome.Done, new WhisparrRenamingView(false, false, true, false, false)),
            answered);
        Assert.True(await RecordedAsync() is { Scenes: true });
    }

    [Fact]
    public async Task RenamingThePersonTurnedOnAgainThemselvesIsForgotten()
    {
        var instance = new NamingInstance(scenes: true);
        var renamer = RenamerHost.WithRenamer();
        var renaming = Over(instance, renamer.Presence);
        await renaming.SettleAsync(TestCt);
        await renamer.DisableAsync();

        instance.Person(movies: false, scenes: true);
        await renaming.SettleAsync(TestCt);

        Assert.True(instance.Flags.Scenes);
        Assert.Null(await RecordedAsync());
        Assert.Single(instance.Writes);
    }

    [Fact]
    public async Task TurningBackOnRestoresExactlyWhatCoveTurnedOffAndOnlyWithoutRenamer()
    {
        var instance = new NamingInstance(scenes: true);
        var before = instance.Naming.DeepClone();
        var renamer = RenamerHost.WithRenamer();
        var renaming = Over(instance, renamer.Presence);
        await renaming.SettleAsync(TestCt);

        Assert.Equal(
            RenamingActionOutcome.RenamerActive, (await renaming.TurnBackOnAsync(TestCt)).Outcome);
        Assert.False(instance.Flags.Scenes);

        await renamer.DisableAsync();
        var turnedOn = await renaming.TurnBackOnAsync(TestCt);

        Assert.Equal(
            new RenamingActionResult(
                RenamingActionOutcome.Done, new WhisparrRenamingView(false, false, false, false, false)),
            turnedOn);
        Assert.True(JsonNode.DeepEquals(before, instance.Naming), instance.Naming.ToJsonString());
        Assert.Null(await RecordedAsync());
    }

    [Theory]
    [InlineData(NotTaken.RefusesTheWrite, RenamingActionOutcome.Refused, 2)]
    [InlineData(NotTaken.HasNoReadableNaming, RenamingActionOutcome.Refused, 1)]
    [InlineData(NotTaken.FailsWhileAnswering, RenamingActionOutcome.NotAnswered, 2)]
    [InlineData(NotTaken.DropsTheConnection, RenamingActionOutcome.NotAnswered, 2)]
    public async Task AWhisparrThatDoesNotSayItTurnedBackOnKeepsTheOffer(
        NotTaken how, RenamingActionOutcome outcome, int writes)
    {
        var instance = new NamingInstance(scenes: true);
        var renamer = RenamerHost.WithRenamer();
        var renaming = Over(instance, renamer.Presence);
        await renaming.SettleAsync(TestCt);
        await renamer.DisableAsync();
        _log.Entries.Clear();

        instance.RefusesTheWrite = how is NotTaken.RefusesTheWrite;
        instance.FailsAfterTheWrite = how is NotTaken.FailsWhileAnswering;
        instance.StopsAnsweringTheWrite = how is NotTaken.DropsTheConnection;
        if (how is NotTaken.HasNoReadableNaming)
        {
            instance.Naming.Clear();
        }

        var answered = await renaming.TurnBackOnAsync(TestCt);

        Assert.Equal(outcome, answered.Outcome);
        Assert.True(answered.Renaming.RenameScenesTurnedOff);
        Assert.Equal(new RenamingTurnedOff { Scenes = true }, await RecordedAsync());
        Assert.Equal(LogLevel.Warning, Assert.Single(_log.Entries).Level);
        Assert.Equal(writes, instance.Writes.Count);
    }

    public enum NotTaken
    {
        RefusesTheWrite,
        HasNoReadableNaming,
        FailsWhileAnswering,
        DropsTheConnection,
    }

    // A held reading still warns about the settings the write just turned off.
    [Fact]
    public async Task AWriteDropsTheHeldSetupReading()
    {
        var checks = 0;
        var hold = new SetupReadingHold(
            (_, _) =>
            {
                checks++;
                return Task.FromResult(new SetupReading(Address, MonitorHost.Ready));
            },
            TimeProvider.System);
        await using var services = Scopes();
        var scopes = services.GetRequiredService<IServiceScopeFactory>();
        await hold.ReadAsync(scopes, TestCt);

        await Over(new NamingInstance(scenes: true), RenamerHost.WithRenamer().Presence, hold)
            .SettleAsync(TestCt);
        await hold.ReadAsync(scopes, TestCt);

        Assert.Equal(2, checks);
    }

    private ServiceProvider Scopes()
        => new ServiceCollection().AddScoped(_ => _tables.NewCredentials()).BuildServiceProvider();

    private async Task<RenamingTurnedOff?> RecordedAsync()
        => (await _options.LoadAsync(TestCt)).Connection?.RenamingTurnedOff;

    private WhisparrRenaming Over(
        NamingInstance instance, RenamerPresence renamer, SetupReadingHold? hold = null)
        => new(
            new WhisparrAccess(
                _options,
                _tables.NewCredentials(),
                instance.Source,
                new MetadataSourcePort(NullLogger<MetadataSourcePort>.Instance),
                hold ?? SetupHolds.HoldingNothing(),
                _log),
            renamer,
            _gate);
}
