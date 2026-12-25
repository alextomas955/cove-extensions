using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Library;
using WhisparrSync.Linking;
using WhisparrSync.Monitoring;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// The job-status projection copies the host's Summary straight onto the wire. A run whose last
// progress call is not its own summary therefore publishes the host's sentence, which a test
// asserting only on the run's own string would not see.
public sealed class SyncLibraryJobTests
{
    private const string AcceptedFixture = "whisparr-v5-5.0.0.320-scene-add-accepted.json";

    // The host writes this sentence into the job summary of every unit-mode job once the last unit
    // completes. Transcribed from the host rather than composed, so the phrasing a reader sees is
    // what is asserted.
    private const string HostsOwnUnitSentence = "5,898 of 5,898 units succeeded";

    private static readonly string[] ForbiddenFragments =
        ["batch", "chunk", "unit", "slice", "succeeded"];

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // A build that linked every file and a build the filesystem refused every link of both leave
    // the linked figure at zero, because neither made a name the run counts. The refusal is the
    // only thing that tells them apart, so a build report dropping it describes a clean pass over
    // a library nothing was linked in. What refuses it is the library's own permissions, which
    // refuse every file under the same owner, so the run is red on the whole library or on none of
    // it.
    [Fact]
    public void ABuildRefusedEveryLinkSaysSoRatherThanReportingACleanPass()
        => Assert.Equal(
            "1 folder created, 0 imported by Whisparr. Some files were "
                + "not linked: Cove could not create a hard link to them. Give the account Cove "
                + "runs as write access to those files.",
            ReflectOwnedJob.SummaryOf(
                SyncLibraryJob.ReportedBuild(
                    new TreeBuild(
                        "/library/.wsync/1",
                        Created: true,
                        Linked: 0,
                        AlreadyThere: 0,
                        OnAnotherDevice: 0,
                        Refused: 2),
                    "/library")));

    [Fact]
    public async Task TheRunOffersEveryIdentifierTheLibraryStreamYields()
    {
        var offered = new List<string>();
        var progress = new RecordingJobProgress();

        var run = await RunAsync(
            Identifiers(4),
            progress,
            (identity, _) =>
            {
                offered.Add(identity);
                return Task.FromResult<WhisparrResponse?>(Accepted);
            });

        Assert.Equal(SyncLibraryRunOutcome.Completed, run.Outcome);
        Assert.Equal(4, run.Registered);
        Assert.Equal([4], progress.DeclaredUnitCounts);
        Assert.Equal(4, offered.Count);
        Assert.Equal(4, progress.Units.Count);
    }

    // A run that declared zero units never derives a fraction and would sit in the job list with
    // no ending, so it declares no count at all.
    [Fact]
    public async Task ARunThatCouldNotBeAimedOffersNothingAndSaysSo()
    {
        var progress = new RecordingJobProgress();
        await using var provider = Scopes(StubLibraryIdentities.OfScenes(Identifiers(3)));

        var run = await SyncLibraryJob.RunAsync(
            provider.GetRequiredService<IServiceScopeFactory>(),
            (_, _) => Task.FromResult<SyncLibraryAiming?>(null),
            progress,
            TestCt);

        Assert.Null(run);
        Assert.Empty(progress.Units);
        Assert.Empty(progress.DeclaredUnitCounts);
        Assert.Equal(SyncLibraryJob.NoInstanceLine, Assert.Single(progress.Summaries));
    }

    // The projection fills both the summary and the sub-task from the host's job, and the host
    // copies its summary over the sub-task, so both are asserted.
    [Fact]
    public async Task WhatTheWireCarriesAboutTheRunCountsScenesAndNothingElse()
    {
        var progress = new RecordingJobProgress();

        await RunAsync(
            Identifiers(3),
            progress,
            (_, _) => Task.FromResult<WhisparrResponse?>(Accepted));

        var ending = progress.Summaries[^1];
        var reported = BulkJobStatus.From(Finished(ending));

        foreach (var forbidden in ForbiddenFragments)
        {
            Assert.DoesNotContain(forbidden, reported.Summary!, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(forbidden, reported.SubTask!, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains("scenes added", reported.Summary!, StringComparison.Ordinal);
    }

    // The projection copies whatever the host holds, so nothing downstream filters the phrasing
    // out. This is why a run's last progress call has to be its own summary.
    [Fact]
    public void TheHostsOwnUnitSentenceReachesTheWireWhereARunLetsItStand()
    {
        var reported = BulkJobStatus.From(Finished(HostsOwnUnitSentence));

        Assert.Equal(HostsOwnUnitSentence, reported.Summary);
        Assert.Equal(HostsOwnUnitSentence, reported.SubTask);
    }

    private static WhisparrResponse Accepted
        => RecordingWhisparrClient.Json(201, ProbeFixtures.Read(AcceptedFixture));

    // The sub-task carries the summary because the host copies one over the other when it
    // finalizes successful work.
    private static JobInfo Finished(string ending)
        => new(
            "job-1",
            "ext:com.alextomas955.whisparrsync:sync-library",
            "a library run",
            JobStatus.Completed,
            1d,
            ending,
            DateTime.UnixEpoch,
            DateTime.UnixEpoch,
            null,
            UnitsTotal: 3,
            UnitsCompleted: 3,
            UnitsSucceeded: 3,
            UnitsFailed: 0,
            UnitsSkipped: 0,
            Summary: ending);

    private static async Task<SyncLibraryRun> RunAsync(
        IReadOnlyList<string> identifiers,
        RecordingJobProgress progress,
        Func<string, CancellationToken, Task<WhisparrResponse?>> register)
    {
        await using var provider = Scopes(StubLibraryIdentities.OfScenes(identifiers));
        var links = new InMemoryTreeLinks();

        var run = await SyncLibraryJob.RunAsync(
            provider.GetRequiredService<IServiceScopeFactory>(),
            (_, _) => Task.FromResult<SyncLibraryAiming?>(
                new SyncLibraryAiming(
                    MetadataSource.StashDb,
                    (identity, _, ct) => Offered(register, identity, ct),
                    Monitor: null,
                    Link: new ReflectOwnedAiming(
                        (folder, _) => Task.FromResult(new AddressedFolder(folder, null, folder, [])),
                        (_, _) => throw new InvalidOperationException("Nothing attaches here."),
                        (_, _) => throw new InvalidOperationException("Nothing is recorded here.")),
                    RootOrder: [],
                    OutOfReach: [],
                    Tree: new TreeAiming(
                        [], new TreeReconcileStep(links), links, (_, _, _) => AsyncEnumerable.Empty<string>()),
                    Sweep: new TreeSweepStep(links, TimeProvider.System),
                    Tally: new LinkTally(),
                    Relocate: (_, _, _, _) => throw new InvalidOperationException("Nothing relocates here."),
                    IdentifyFiles: (_, _, _) => Task.FromResult<IReadOnlyDictionary<string, RegisteredScene>>(
                        new Dictionary<string, RegisteredScene>()),
                    ReadFile: (_, _) => throw new InvalidOperationException("Nothing links here."))),
            progress,
            TestCt);
        return run!;
    }

    private static ServiceProvider Scopes(ILibrarySceneIdentityPort identities)
        => new ServiceCollection()
            .AddSingleton(identities)
            .AddSingleton<ICoveLibraryPort>(new RecordingLibrary(true, []))
            .AddSingleton(InstanceRoots.Of())
            .BuildServiceProvider();

    private static List<string> Identifiers(int count)
        => [.. Enumerable.Range(1, count).Select(n => $"{n:x8}-0000-4000-8000-000000000000")];

    private static async Task<SyncRegistration> Offered(
        Func<string, CancellationToken, Task<WhisparrResponse?>> register,
        string identity,
        CancellationToken ct)
        => SyncRegistration.Offered(await register(identity, ct));
}
