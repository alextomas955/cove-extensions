using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.DTOs;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Import;

// Each pass here is one the worker ran.
public sealed class BackstopPassTests
{
    private const string Root = WhisparrDouble.RootFolder;

    private static readonly DateTimeOffset Noon = new(2026, 8, 30, 12, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Now = Noon.AddDays(1);

    private static readonly DateTimeOffset BeforeAll = Noon.AddMinutes(-5);

    // The address is stored apart from what Cove knows about Whisparr, so the one can be there
    // without the other. What Whisparr imported before that pass is not Cove's to import, and what
    // it imports afterwards is, also where the pass itself got no answer and where Whisparr's clock
    // is behind.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithNoRecordOfTheConnectionAPassImportsNothingAndTheNextOneWhatCameAfterIt(bool whisparrIsDown)
    {
        await using var host = await StartAsync(mark: null);
        Download(host, 3);
        if (whisparrIsDown)
        {
            host.Whisparr.LosesTheConnectionOn(HttpMethod.Get, "history");
        }

        await using var worker = RunningWorker.Start(host);
        await worker.PassAsync();
        var passedAt = host.Clock.GetUtcNow();
        Assert.Empty(await host.FilesAsync());

        host.Whisparr.Answering = null;
        host.Whisparr.Downloads(SceneId(9), Root + Below(9), passedAt.AddMinutes(-4));
        await worker.PassAsync();
        Assert.Equal([host.LibraryFolder + Below(9)], await PathsAsync(host));
    }

    [Fact]
    public async Task APassImportsWhatCameAfterTheMarkAndMovesTheMarkToTheNewestOfIt()
    {
        await using var host = await StartAsync(mark: Noon.AddMinutes(-2));
        var folder = host.LibraryFolder;
        Download(host, 4);

        await RunningWorker.RunOnePassAsync(host);

        Assert.Equal([.. Enumerable.Range(0, 3).Select(n => folder + Below(n))], await PathsAsync(host));
        var newest = (await host.FilesAsync())[0].VideoId!.Value;
        Assert.Equal(SceneId(0), Assert.Single((await host.VideoAsync(newest)).RemoteIds).RemoteId);
        Assert.Equal(Noon, await MarkAsync(host));
        Assert.Equal(0, (await host.StoredOptionsAsync()).RecordsContained);

        // One scan for all three. Cove puts each scan in its queue as a job of its own.
        Assert.Equal(
            await PathsAsync(host), Assert.Single(host.Scans.Started)!.Paths!.Order(StringComparer.Ordinal));
        Assert.Empty(host.Whisparr.Writes);
    }

    // Three pages exist and the mark is inside the second.
    [Fact]
    public async Task TheWalkStopsAtThePageThatHoldsTheMark()
    {
        await using var host = await StartAsync(mark: Noon.AddMinutes(-60));
        Report(host, (2 * BackstopWalk.PageSize) + 1, there: [0, 60, 61]);

        await RunningWorker.RunOnePassAsync(host);

        Assert.Equal(["1", "2"], PagesRead(host));
        Assert.Equal([host.LibraryFolder + Below(0), host.LibraryFolder + Below(60)], await PathsAsync(host));
    }

    // The pages come newest first, so the record of the delete can be read before the one of the file. Whisparr
    // writes "ManualOverride" where it only makes a new record of the same file.
    [Theory]
    [InlineData("Upgrade", 0, false)]
    [InlineData("Upgrade", BackstopWalk.PageSize, false)]
    [InlineData("Manual", BackstopWalk.PageSize, false)]
    [InlineData("ManualOverride", 0, true)]
    [InlineData("ManualOverride", BackstopWalk.PageSize, true)]
    public async Task AFileThatWhisparrDeletedIsNotListed(string reason, int recordsBetween, bool isListed)
    {
        await using var host = await StartAsync(mark: Noon.AddHours(-3));
        Missing(host, 0, Noon.AddHours(-2));
        OtherRecords(host, recordsBetween, Noon.AddHours(-1));
        host.Whisparr.Deletes(SceneId(0), Root + Below(0), Noon, reason);

        await RunningWorker.RunOnePassAsync(host);

        Assert.Equal(isListed ? [Root + Below(0)] : [], (await host.RefusedAsync()).Select(listed => listed.Path));
    }

    // Whisparr writes the time of a record in whole seconds, so the two can have the same one.
    [Theory]
    [InlineData(0, 2)]
    [InlineData(BackstopWalk.PageSize, 2)]
    [InlineData(0, 0)]
    public async Task AFileThatWhisparrGotAgainAtTheSamePathIsListed(int recordsBetween, int hoursBetween)
    {
        await using var host = await StartAsync(mark: Noon.AddHours(-4));
        Missing(host, 0, Noon.AddHours(-3));
        host.Whisparr.Deletes(SceneId(0), Root + Below(0), Noon.AddHours(-hoursBetween));
        OtherRecords(host, recordsBetween, Noon.AddHours(-1));
        Missing(host, 0, Noon);

        await RunningWorker.RunOnePassAsync(host);

        Assert.Equal(Root + Below(0), Assert.Single(await host.RefusedAsync()).Path);
    }

    // Only a few files are listed, and a deleted one must not take the place of one that can still arrive.
    [Theory]
    [InlineData(0)]
    [InlineData(BackstopWalk.PageSize)]
    public async Task DeletedFilesDoNotKeepAnOlderMissingOneOffTheList(int recordsBetween)
    {
        await using var host = await StartAsync(mark: Noon.AddHours(-6));
        Missing(host, 9, Noon.AddHours(-5));
        OtherRecords(host, recordsBetween, Noon.AddHours(-4));
        for (var n = 0; n < ImportRootRefusals.NewestPathsKept; n++)
        {
            Missing(host, n, Noon.AddHours(-3).AddMinutes(n));
        }

        OtherRecords(host, recordsBetween, Noon.AddHours(-2));
        for (var n = 0; n < ImportRootRefusals.NewestPathsKept; n++)
        {
            host.Whisparr.Deletes(SceneId(n), Root + Below(n), Noon.AddMinutes(n));
        }

        await RunningWorker.RunOnePassAsync(host);

        Assert.Equal(Root + Below(9), Assert.Single(await host.RefusedAsync()).Path);
    }

    // The pass took the records, so no later one reads them again.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADeletedFileThatWhisparrDidNotAnswerAboutLeavesTheListInTheNextPass(bool isRunAgain)
    {
        await using var host = await StartAsync(mark: Noon.AddHours(-3));
        Missing(host, 0, Noon.AddHours(-2));
        OtherRecords(host, BackstopWalk.PageSize, Noon.AddHours(-1));
        host.Whisparr.Deletes(SceneId(0), Root + Below(0), Noon);
        host.Whisparr.LosesTheConnectionOn(HttpMethod.Get, "history/movie");
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        Assert.Single(await host.RefusedAsync());

        // A file that is run again and is still missing is listed anew.
        host.Whisparr.Answering = null;
        if (isRunAgain)
        {
            await host.PostAsync<ImportRetryResult>("import/banner/retry", new ImportRetryRequest(Root, Root + Below(0)));
            Assert.Single(await host.RefusedAsync());
        }

        await worker.PassAsync();

        Assert.Empty(await host.RefusedAsync());
    }

    // The history check reads the newest files first, so an older one takes no place from them. Each file that
    // Whisparr is asked about is a request.
    [Fact]
    public async Task ManyOlderFilesPushNoNewerOneOffTheListAndWhisparrIsAskedOnlyAboutWhatIsListed()
    {
        await using var host = await StartAsync(mark: Noon.AddHours(-2));
        var count = (2 * BackstopWalk.PageSize) + 1;
        for (var n = 0; n < count; n++)
        {
            Missing(host, n);
        }

        await RunningWorker.RunOnePassAsync(host);

        Assert.Equal(
            [Root + Below(0), Root + Below(1), Root + Below(2)], (await host.RefusedAsync()).Select(listed => listed.Path));
        Assert.Equal(count, Assert.Single((await host.StoredOptionsAsync()).InstanceSettings.ImportRefusals).CountSinceLastSuccess);
        Assert.Equal(
            ImportRootRefusals.NewestPathsKept,
            host.Whisparr.Requests.Count(sent => sent.Is(HttpMethod.Get, "history/movie")));
    }

    // A save that connects an address sets the mark to the time of the save, so what is older predates
    // the connection. Moving the mark back would take it in at the next pass.
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public async Task APassThatFindsNothingAfterTheMarkImportsNothingAndLeavesTheMark(int older)
    {
        await using var host = await StartAsync(mark: Noon.AddMinutes(30));
        Download(host, older);

        await RunningWorker.RunOnePassAsync(host);

        Assert.Empty(await host.FilesAsync());
        Assert.Empty(host.Scans.Started);
        Assert.Equal(Noon.AddMinutes(30), await MarkAsync(host));
    }

    // The mark is a position in the history of one Whisparr.
    [Theory]
    [InlineData("http://whisparr-elsewhere:6969", true)]
    [InlineData(WhisparrDouble.Address, false)]
    public async Task ASaveDuringAPassLosesTheMarkOnlyWhereItNamesAnotherWhisparr(string address, bool moved)
    {
        await using var host = await StartAsync(BeforeAll);
        Download(host, 1);
        host.Whisparr.Arriving = async sent =>
        {
            if (sent.Is(HttpMethod.Get, "history"))
            {
                host.Whisparr.Arriving = _ => Task.CompletedTask;
                await SaveAsync(host, new { connection = new { address }, upgradeBehavior = "replace" });
            }
        };

        await RunningWorker.RunOnePassAsync(host);

        Assert.Equal(UpgradeBehavior.Replace, (await host.StoredOptionsAsync()).UpgradeBehavior);
        Assert.Equal(moved ? (Now + RunningWorker.PassInterval).AddMinutes(-5) : Noon, await MarkAsync(host));
    }

    // Every write of the settings waits behind the one that is under way.
    [Fact]
    public async Task SettingsCanBeSavedWhileAPassWaitsForTheVersionOfWhisparr()
    {
        await using var host = await StartAsync(BeforeAll);
        Download(host, 3);
        var saves = new List<bool>();
        host.Whisparr.Arriving = async sent =>
        {
            if (sent.Is(HttpMethod.Get, "system/status"))
            {
                var save = SaveAsync(host, new { upgradeBehavior = "replace" });
                saves.Add(await Task.WhenAny(save, Task.Delay(TimeSpan.FromSeconds(5))) == save);
            }
        };

        await RunningWorker.RunOnePassAsync(host);

        // The renaming step, which comes first, reads the version too.
        Assert.True(saves.Count > 1);
        Assert.DoesNotContain(false, saves);
        Assert.Equal(3, (await host.FilesAsync()).Count);
    }

    // A pass can take thousands of files in.
    [Fact]
    public async Task APassAsksForTheVersionOfWhisparrAsOftenForManyFilesAsForOne()
    {
        await using var one = await StartAsync(BeforeAll);
        await using var three = await StartAsync(BeforeAll);
        Download(one, 1);
        Download(three, 3);

        await RunningWorker.RunOnePassAsync(one);
        await RunningWorker.RunOnePassAsync(three);

        Assert.Equal(3, (await three.FilesAsync()).Count);
        Assert.Equal(VersionReads(one), VersionReads(three));
    }

    private static int VersionReads(WhisparrSyncHost host)
        => host.Whisparr.Requests.Count(sent => sent.Is(HttpMethod.Get, "system/status"));

    // The scan reads where the files are when it starts, so it waits for the renames the pass caused.
    [Fact]
    public async Task WithRenamerActiveAPassLeavesTheScanToTheQuietPeriod()
    {
        await using var host = await StartAsync(BeforeAll);
        host.Renamer.Install();
        await host.Library.SceneAsync(SceneId(0));
        var folder = host.LibraryFolder;
        host.Whisparr.Downloads(SceneId(0), $"{Root}/a-studio/download.mp4", Noon);

        await using var worker = RunningWorker.Start(host);
        await worker.PassAsync();
        Assert.Empty(host.Scans.Started);

        await worker.WakeAsync();
        Assert.Equal([folder + "/a-studio/download.mp4"], Assert.Single(host.Scans.Started)!.Paths);
    }

    // The record at the mark is read again by every pass.
    [Fact]
    public async Task ALaterPassOverTheSameNewestRecordStartsNoSecondScan()
    {
        await using var host = await StartAsync(BeforeAll);
        Download(host, 1);
        await using var worker = RunningWorker.Start(host);

        await worker.PassAsync();
        await worker.PassAsync();

        Assert.Equal(2, PagesRead(host).Count);
        Assert.Single(host.Scans.Started);
    }

    [Fact]
    public async Task ALaterPassDoesNotListAFileAgainThatTheReaderHasDismissed()
    {
        await using var host = await StartAsync(BeforeAll);
        Missing(host, 0);
        await using var worker = RunningWorker.Start(host);
        await worker.PassAsync();
        Assert.Single(await host.RefusedAsync());
        await DismissAsync(host);

        await worker.PassAsync();

        Assert.Empty(await host.RefusedAsync());
    }

    [Fact]
    public async Task ALaterPassOverAFileThatIsStillListedGivesItTheReasonFoundThen()
    {
        await using var host = await StartAsync(BeforeAll);
        Missing(host, 0);
        await using var worker = RunningWorker.Start(host);
        await worker.PassAsync();
        host.Whisparr.RootFolders.Clear();
        host.Whisparr.HoldsRootFolder("/elsewhere", accessible: true);

        await worker.PassAsync();

        Assert.Equal(
            [("", Root + Below(0), ImportRefusalCause.OutsideWhisparrRootFolders)], await host.RefusedAsync());
    }

    // Whisparr dates its history to the second, so a file can arrive under the mark's own date after the
    // pass that set the mark.
    [Fact]
    public async Task AFileRecordedInTheMarksOwnSecondAfterThePassIsListed()
    {
        await using var host = await StartAsync(BeforeAll);
        Missing(host, 1, Noon);
        await using var worker = RunningWorker.Start(host);
        await worker.PassAsync();
        await DismissAsync(host);
        Missing(host, 2, Noon);

        await worker.PassAsync();

        Assert.Equal([Root + Below(2)], (await host.RefusedAsync()).Select(refused => refused.Path));
    }

    // An answer nobody got says nothing about the files, so moving the mark would skip them for good.
    [Fact]
    public async Task APassThatCannotReadTheRootFoldersKeepsTheMarkAndTheNextTakesTheFilesIn()
    {
        await using var host = await StartAsync(BeforeAll);
        Download(host, 3);
        host.Whisparr.LosesTheConnectionOn(HttpMethod.Get, "rootfolder");
        await using var worker = RunningWorker.Start(host);

        await worker.PassAsync();
        Assert.Equal(BeforeAll, await MarkAsync(host));

        host.Whisparr.Answering = null;
        await worker.PassAsync();
        Assert.Equal(3, (await host.FilesAsync()).Count);
        Assert.Empty(await host.RefusedAsync());
    }

    // A file imported while Cove has no metadata server would keep its scene without details for good.
    [Fact]
    public async Task WithNoMetadataServerNothingIsImportedUntilOneIsAdded()
    {
        await using var host = await StartAsync(BeforeAll);
        Download(host, 1);
        var servers = host.Configuration.Scraping.MetadataServers.ToList();
        host.Configuration.Scraping.MetadataServers.Clear();
        await using var worker = RunningWorker.Start(host);

        await worker.PassAsync();
        await worker.PassAsync();

        Assert.Empty(await host.FilesAsync());
        Assert.Equal(BeforeAll, await MarkAsync(host));
        Assert.Equal(
            [LogLevel.Information, LogLevel.Debug], LevelsOf(host, "Cove has no metadata server for the source"));

        host.Configuration.Scraping.MetadataServers.AddRange(servers);
        await worker.PassAsync();

        var taken = Assert.Single(await host.FilesAsync()).VideoId!.Value;
        Assert.Equal((taken, SceneId(0)), (host.Metadata.Merged[0].VideoId, host.Metadata.Merged[0].RemoteId));
        Assert.Equal(Noon, await MarkAsync(host));
    }

    // Importing from an order the walk does not understand is how a bulk replay starts.
    [Fact]
    public async Task APageThatIsNotNewestFirstImportsNothingAndKeepsTheMark()
    {
        await using var host = await StartAsync(BeforeAll);
        Download(host, 2);
        var newest = host.Whisparr.History[0]!.DeepClone();
        host.Whisparr.History.RemoveAt(0);
        host.Whisparr.History.Add(newest);

        await RunningWorker.RunOnePassAsync(host);

        Assert.Empty(await host.FilesAsync());
        Assert.Equal(BeforeAll, await MarkAsync(host));
        Assert.Equal([LogLevel.Warning], LevelsOf(host, "RefusedPageOrder"));
    }

    // Each page is in order by itself. The second starts with a file newer than the last one of the first.
    [Fact]
    public async Task APageThatDoesNotGoOnFromTheOneBeforeItIsNotImportedAndTheMarkStays()
    {
        await using var host = await StartAsync(mark: Noon.AddMinutes(-60));
        Report(host, BackstopWalk.PageSize + 1, there: [0, BackstopWalk.PageSize]);
        host.Whisparr.History[^1]!["date"] = host.Whisparr.History[0]!["date"]!.DeepClone();

        await RunningWorker.RunOnePassAsync(host);

        Assert.Equal(["1", "2"], PagesRead(host));
        Assert.Equal([host.LibraryFolder + Below(0)], await PathsAsync(host));
        Assert.Equal(Noon.AddMinutes(-60), await MarkAsync(host));
        Assert.Equal([LogLevel.Warning], LevelsOf(host, "RefusedPageOrder"));
    }

    // Every record carries one instant, so only the records themselves say the page was sent before.
    [Fact]
    public async Task AnAnswerThatRepeatsOnePageForEverIsReadTwiceAndKeepsTheMark()
    {
        await using var host = await StartAsync(BeforeAll);
        for (var n = 0; n < BackstopWalk.PageSize; n++)
        {
            Missing(host, n, Noon);
        }

        var page = new JsonObject { ["records"] = host.Whisparr.History.DeepClone() }.ToJsonString();
        host.Whisparr.Answering = sent =>
        {
            Assert.True(PagesRead(host).Count < 8, "the walk did not end");
            return sent.Is(HttpMethod.Get, "history") ? WhisparrDouble.Json(HttpStatusCode.OK, page) : null;
        };

        await RunningWorker.RunOnePassAsync(host);

        Assert.Equal(["1", "2"], PagesRead(host));
        Assert.Equal(BeforeAll, await MarkAsync(host));
    }

    // Whisparr's pages are counted from the newest record, so a file that arrives during the walk moves
    // the rest one place down.
    [Fact]
    public async Task FilesThatArriveDuringTheWalkDoNotStopIt()
    {
        await using var host = await StartAsync(mark: Noon.AddMinutes(-55));
        Report(host, 56, there: [0, 49, 50, 55]);
        host.Whisparr.Arriving = sent =>
        {
            if (sent.Is(HttpMethod.Get, "history") && sent.Query("page") == "2")
            {
                host.Whisparr.Downloads(SceneId(900), Root + Below(900), Noon.AddMinutes(1));
                host.Whisparr.Downloads(SceneId(901), Root + Below(901), Noon.AddMinutes(1));
            }

            return Task.CompletedTask;
        };

        await RunningWorker.RunOnePassAsync(host);

        Assert.Equal(
            [.. new[] { 0, 49, 50, 55 }.Select(n => host.LibraryFolder + Below(n))], await PathsAsync(host));
        Assert.Equal(Noon, await MarkAsync(host));
    }

    [Fact]
    public async Task ASecondThatFillsMoreThanOnePageIsReadToItsEnd()
    {
        await using var host = await StartAsync(BeforeAll);
        Report(host, BackstopWalk.PageSize + 1, there: [0, BackstopWalk.PageSize], apart: TimeSpan.Zero);

        await RunningWorker.RunOnePassAsync(host);

        Assert.Equal(["1", "2"], PagesRead(host));
        Assert.Equal(2, (await host.FilesAsync()).Count);
    }

    // What a proxy in front of Whisparr can answer.
    [Theory]
    [InlineData("not json at all")]
    [InlineData("[]")]
    public async Task AnAnswerThatIsNotAPageKeepsTheMark(string body)
    {
        await using var host = await StartAsync(BeforeAll);
        host.Whisparr.Answering = sent =>
            sent.Is(HttpMethod.Get, "history") ? WhisparrDouble.Json(HttpStatusCode.OK, body) : null;

        await RunningWorker.RunOnePassAsync(host);

        Assert.Equal(BeforeAll, await MarkAsync(host));
        Assert.Equal([LogLevel.Warning], LevelsOf(host, "RefusedUnreadableAnswer"));
    }

    // A walk that ended on such a file would leave the mark where it was, and every later pass would end
    // on it again. The files are counted once each, because no later pass reads the older ones.
    [Fact]
    public async Task AFileWhoseImportBreaksIsCountedOnceAndThePassGoesOn()
    {
        await using var host = await StartAsync(BeforeAll);
        var folder = host.LibraryFolder;
        host.Scans.Refusing = path => path == folder + Below(1) ? null : new IOException("the disk went away");
        Download(host, 3);
        await using var worker = RunningWorker.Start(host);

        await worker.PassAsync();
        Assert.Equal([folder + Below(1)], await PathsAsync(host));
        Assert.Equal(Noon, await MarkAsync(host));
        Assert.Equal(2, (await host.StoredOptionsAsync()).RecordsContained);

        await worker.PassAsync();
        Assert.Equal(2, (await host.StoredOptionsAsync()).RecordsContained);

        host.Whisparr.Downloads(SceneId(9), Root + Below(9), Noon.AddMinutes(1));
        await worker.PassAsync();
        Assert.Equal(3, (await host.StoredOptionsAsync()).RecordsContained);
    }

    // One pass saves every scene it reads. What Cove could not save for one of them is not sent again
    // with the next.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASceneWhoseDetailsCannotBeSavedDoesNotStopTheNextOne(bool raisedByCove)
    {
        await using var host = await StartAsync(BeforeAll);
        Download(host, 2);
        var merging = host.Metadata.Merging;
        host.Metadata.Merging = async video =>
        {
            await merging(video);
            if (host.Metadata.Merged.Count == 1 && raisedByCove)
            {
                throw new HttpRequestException("The provider does not answer.");
            }

            video.StudioId = host.Metadata.Merged.Count == 1 ? 99999 : null;
            return true;
        };

        await RunningWorker.RunOnePassAsync(host);

        Assert.Equal(2, (await host.FilesAsync()).Count);
        Assert.Null((await host.VideoAsync(host.Metadata.Merged[0].VideoId)).Title);
        Assert.Equal("Title from the provider", (await host.VideoAsync(host.Metadata.Merged[1].VideoId)).Title);
        Assert.Equal(0, (await host.StoredOptionsAsync()).RecordsContained);
        Assert.Equal(Noon, await MarkAsync(host));
    }

    // One pass reads all of the history over one database context. A scene left on it is compared again at
    // every later save, and the memory grows with the history.
    [Fact]
    public async Task APassHoldsOnlyTheSceneItIsSaving()
    {
        var held = new List<int>();
        await using var host = await StartAsync(BeforeAll, services => services.AddScoped<IMetadataServerService>(
            scope => new HeldScenes(scope.GetRequiredService<DbContext>(), held)));
        Download(host, 5);

        await RunningWorker.RunOnePassAsync(host);

        Assert.Equal([1, 1, 1, 1, 1], held);
    }

    // Cove stops its extensions while a provider is asked. The next start reads the record again.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APassThatIsStoppedInsideAnImportKeepsTheMarkAndLogsNoFailure(bool whileItSaves)
    {
        await using var host = await StartAsync(BeforeAll);
        Download(host, 2);
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Metadata.Merging = video =>
        {
            video.Title = "Taken from the source";
            asked.SetResult();
            return stopped.Task;
        };
        await using var worker = RunningWorker.Start(host);

        worker.Fire(RunningWorker.PassInterval);
        await asked.Task.WaitAsync(WhisparrSyncHost.Budget, TestContext.Current.CancellationToken);
        var stopping = worker.StopAsync();
        if (whileItSaves)
        {
            stopped.SetResult(true);
        }
        else
        {
            stopped.SetException(new OperationCanceledException());
        }

        await stopping;

        Assert.Single(host.Scans.Imported);
        Assert.Equal(BeforeAll, await MarkAsync(host));
        Assert.Equal(0, (await host.StoredOptionsAsync()).RecordsContained);
        Assert.DoesNotContain(host.Log.Lines, line => line.Level >= LogLevel.Warning);
        Assert.Empty(LevelsOf(host, "applied nothing"));
    }

    [Fact]
    public async Task ARecordThatNamesNoPathIsPassedOverAndLoggedAsRefused()
    {
        await using var host = await StartAsync(BeforeAll);
        Download(host, 1);
        host.Whisparr.History[0]!["data"]!.AsObject().Remove("importedPath");

        await RunningWorker.RunOnePassAsync(host);

        Assert.Empty(await host.FilesAsync());
        Assert.Equal(Noon, await MarkAsync(host));
        Assert.Single(LevelsOf(host, "named no path that could be read"));
    }

    [Theory]
    [InlineData("config/metadatasource")]
    [InlineData("history")]
    public async Task AKeyWhisparrTurnsDownIsNamedAsThatAndKeepsTheMark(string route)
    {
        await using var host = await StartAsync(BeforeAll);
        Download(host, 1);
        host.Whisparr.Answering = sent =>
            sent.Is(HttpMethod.Get, route) ? new HttpResponseMessage(HttpStatusCode.Unauthorized) : null;

        await RunningWorker.RunOnePassAsync(host);

        Assert.Equal(BeforeAll, await MarkAsync(host));
        Assert.Equal([LogLevel.Warning], LevelsOf(host, "RefusedKeyRejected"));
    }

    // Whisparr can stay down for days, so a refusal is a warning when it starts and debug while it
    // repeats. No record is read while the provider that identifies its scene is not known.
    [Fact]
    public async Task ARepeatedRefusalWarnsOnceAndTheFirstPassThatReadsAgainSaysSo()
    {
        await using var host = await StartAsync(BeforeAll);
        Download(host, 1);
        await using var worker = RunningWorker.Start(host);

        host.Whisparr.LosesTheConnectionOn(HttpMethod.Get, "config/metadatasource");
        await worker.PassAsync();
        await worker.PassAsync();
        Assert.Empty(PagesRead(host));
        Assert.Equal(BeforeAll, await MarkAsync(host));

        host.Whisparr.Answering = null;
        await worker.PassAsync();
        await worker.PassAsync();
        host.Whisparr.LosesTheConnectionOn(HttpMethod.Get, "history");
        await worker.PassAsync();

        Assert.Equal([LogLevel.Warning, LogLevel.Debug, LogLevel.Warning], LevelsOf(host, "RefusedUnreachable"));
        Assert.Equal([LogLevel.Warning, LogLevel.Debug], LevelsOf(host, "about its metadata source"));
        Assert.Single(LevelsOf(host, "read its history again"));
    }

    // A connection set again is a new start.
    [Fact]
    public async Task WithTheKeyClearedNothingIsAskedAndARefusalAfterItIsSetAgainWarnsAgain()
    {
        await using var host = await StartAsync(BeforeAll);
        host.Whisparr.LosesTheConnectionOn(HttpMethod.Get, "history");
        await using var worker = RunningWorker.Start(host);
        await worker.PassAsync();

        await SaveAsync(host, new { connection = new { address = WhisparrDouble.Address, keyWrite = "clear" } });
        host.Whisparr.Forget();
        await worker.PassAsync();
        Assert.Empty(host.Whisparr.Requests);

        await SaveAsync(host, new
        {
            connection = new { address = WhisparrDouble.Address, keyWrite = "replace", apiKey = WhisparrDouble.ApiKey },
        });
        await worker.PassAsync();

        Assert.Equal([LogLevel.Warning, LogLevel.Warning], LevelsOf(host, "RefusedUnreachable"));
    }

    private static async Task<WhisparrSyncHost> StartAsync(
        DateTimeOffset? mark, Action<IServiceCollection>? replacing = null)
    {
        var host = await WhisparrSyncHost.StartAsync(clock: new MovableClock(Now), alsoReplacing: replacing);
        host.AddLibraryFolder();
        await host.StoreOptionsAsync(new WhisparrSyncOptions
        {
            Connection = mark is { } at ? new WhisparrSyncConnection { BackstopWatermarkUtc = at } : null,
        });
        return host;
    }

    private static void Download(WhisparrSyncHost host, int until, int from = 0)
    {
        for (var n = from; n < until; n++)
        {
            host.Whisparr.Downloads(SceneId(n), Root + Below(n), Noon.AddMinutes(-n));
        }
    }

    // As Download, with a file on the disk for some only. A case about pages needs that many records, and
    // an import for each of them takes seconds.
    private static void Report(WhisparrSyncHost host, int until, int[] there, TimeSpan? apart = null)
    {
        for (var n = 0; n < until; n++)
        {
            var at = Noon - (n * (apart ?? TimeSpan.FromMinutes(1)));
            if (there.Contains(n))
            {
                host.Whisparr.Downloads(SceneId(n), Root + Below(n), at);
            }
            else
            {
                Missing(host, n, at);
            }
        }
    }

    private static void Missing(WhisparrSyncHost host, int n, DateTimeOffset? at = null)
        => host.Whisparr.Reports(SceneId(n), Root + Below(n), 20, at ?? Noon.AddMinutes(-n));

    private static void OtherRecords(WhisparrSyncHost host, int count, DateTimeOffset at)
    {
        for (var n = 1; n <= count; n++)
        {
            host.Whisparr.Deletes(SceneId(n), Root + Below(n), at.AddSeconds(n), "ManualOverride");
        }
    }

    private static async Task<DateTimeOffset?> MarkAsync(WhisparrSyncHost host)
        => (await host.StoredOptionsAsync()).Connection?.BackstopWatermarkUtc;

    private static async Task<IEnumerable<string>> PathsAsync(WhisparrSyncHost host)
        => (await host.FilesAsync()).Select(file => file.Path);

    private static List<string?> PagesRead(WhisparrSyncHost host)
        => [.. host.Whisparr.Requests.Where(sent => sent.Is(HttpMethod.Get, "history")).Select(sent => sent.Query("page"))];

    private static IEnumerable<LogLevel> LevelsOf(WhisparrSyncHost host, string said)
        => host.Log.Lines.Where(line => line.Message.Contains(said, StringComparison.Ordinal)).Select(line => line.Level);

    private static Task<WhisparrSyncSettingsSaveResult> SaveAsync(WhisparrSyncHost host, object save)
        => host.PutAsync<WhisparrSyncSettingsSaveResult>("settings", save);

    private static async Task DismissAsync(WhisparrSyncHost host)
        => await host.PostAsync<ImportBannerView>(
            "import/banner/dismiss", await host.GetAsync<ImportBannerView>("import/banner"));

    private static string SceneId(int n)
        => string.Create(CultureInfo.InvariantCulture, $"33333333-3333-4333-8333-{n:D12}");

    private static string Below(int n) => string.Create(CultureInfo.InvariantCulture, $"/arrived/scene{n:D3}.mp4");

    // Notes how many scenes the pass's own context holds each time it asks a provider about one.
    private sealed class HeldScenes(DbContext db, List<int> held) : IMetadataServerService
    {
        public Task<bool> MergeVideoAsync(
            Video video, string endpoint, string videoId, MetadataServerVideoImportRequestDto? importConfig,
            CancellationToken ct)
        {
            held.Add(db.ChangeTracker.Entries<Video>().Count());
            video.Title = "Title from the provider";
            return Task.FromResult(true);
        }
    }
}
