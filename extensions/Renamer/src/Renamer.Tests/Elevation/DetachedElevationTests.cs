using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using Renamer.Execution;
using Renamer.Jobs;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Elevation;

public sealed class DetachedElevationTests
{
    [Fact]
    public async Task TheLoadTimeJournalAssertion_RunsEveryCommandAsSystem()
    {
        await using var library = await LibraryDatabase.CreateAsync();
        var ext = RenamerFixture.Create();
        ((IStatefulExtension)ext).SetStore(new FakeStore());

        library.Principals.Set(CovePrincipal.Anonymous());
        library.CommandsExecuted.Clear();

        await ext.InitializeAsync(library.HostServices().BuildShipped(ext));

        AssertRanEntirelyAsSystem(library);
    }

    [Fact]
    public async Task TheBatchPlanningRead_RunsEveryCommandAsSystem()
    {
        using var dir = new TempDir();
        await using var library = await LibraryDatabase.CreateAsync();

        string folderPath = dir.Root.Replace('\\', '/');
        int videoId;
        await using (var seed = library.NewContext())
        {
            // The file already has its name, so the run stops after planning.
            (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(seed, folderPath, "My Film.mkv", "My Film");
        }

        File.WriteAllText(Path.Combine(dir.Root, "My Film.mkv"), "bytes");

        var (ext, _) = await LoadedExtensionAsync(library, TitleOnlyOptions());

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [videoId], new FakeJobProgress(), default);

        AssertRanEntirelyAsSystem(library);

        await using var db = library.NewContext();
        Assert.Null(await new CoveRevertJournal(db).ReadUndoTargetAsync());
    }

    [Fact]
    public async Task TheBatchFolderPreCreateAndExecutor_RunEveryCoveReadAsSystem()
    {
        using var dir = new TempDir();
        await using var library = await LibraryDatabase.CreateAsync();

        string folderPath = dir.Root.Replace('\\', '/');
        int videoId;
        await using (var seed = library.NewContext())
        {
            (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(seed, folderPath, "raw.mkv", "My Film");
        }

        File.WriteAllText(Path.Combine(dir.Root, "raw.mkv"), "bytes");

        // Only a folder that does not exist yet makes the pass over destination folders issue a command.
        var options = TitleOnlyOptions() with
        {
            PathDestinations =
                [new PathDestinationRule
                {
                    Pattern = folderPath, Dest = Dest.At(folderPath, "sorted"), IsRegex = false,
                }],
        };

        var (ext, _) = await LoadedExtensionAsync(library, options, folderPath);

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [videoId], new FakeJobProgress(), default);

        await AssertEveryCoveReadRanAsSystemAsync(library);

        await using var db = library.NewContext();
        Assert.Equal(1, await db.Set<Folder>().AsNoTracking().CountAsync(f => f.Path == folderPath + "/sorted"));
        Assert.True(File.Exists(Path.Combine(dir.Root, "sorted", "My Film.mkv")));
    }

    // Cove's job queue started before any request, so a queued job has no principal at all.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheScanLibraryJobBody_RunsEveryCommandAsSystem(bool enteredWithNoPrincipal)
    {
        await using var library = await LibraryDatabase.CreateAsync();
        var (ext, _) = await LoadedExtensionAsync(library, TitleOnlyOptions());
        var prior = EnterWith(library, enteredWithNoPrincipal);

        // An empty library still loads the list of ids, which is the command this case needs.
        await ext.RunScanLibraryJobAsync(
            library.Principals.Current, [RenamerFileKind.Video], null,
            new ScanRun("elevation-run", JobOwner.FromPrincipal(library.Principals.Current)?.Key),
            new FakeJobProgress(), default);

        AssertRanEntirelyAsSystem(library, prior);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheRenamerLibraryJobBody_RunsEveryCommandAsSystem(bool enteredWithNoPrincipal)
    {
        await using var library = await LibraryDatabase.CreateAsync();
        var (ext, _) = await LoadedExtensionAsync(library, TitleOnlyOptions());
        var prior = EnterWith(library, enteredWithNoPrincipal);

        await ext.RunRenamerLibraryJobAsync(
            library.Principals.Current, [RenamerFileKind.Video], new FakeJobProgress(), default);

        AssertRanEntirelyAsSystem(library, prior);
    }

    private static PrincipalKind? EnterWith(LibraryDatabase library, bool noPrincipal)
    {
        if (!noPrincipal)
        {
            return PrincipalKind.Anonymous;
        }

        library.Principals.Set(null);
        library.CommandsExecuted.Clear();
        return null;
    }

    // A queued job enters with no principal, so no principal must come back, not Anonymous.
    private static void AssertRanEntirelyAsSystem(
        LibraryDatabase library, PrincipalKind? expectedPriorKind = PrincipalKind.Anonymous)
    {
        var recorded = library.CommandsExecuted.ToList();

        Assert.NotEmpty(recorded);
        Assert.All(recorded, c => Assert.Equal(PrincipalKind.System, c.Principal));
        Assert.Equal(expectedPriorKind, library.Principals.Current?.Kind);
    }

    // The journal's scope is not elevated: its tables are the extension's own and have none of Cove's query
    // filters. So only commands that name one of Cove's tables count.
    private static async Task AssertEveryCoveReadRanAsSystemAsync(LibraryDatabase library)
    {
        var recorded = library.CommandsExecuted.ToList();
        var tables = await TablesByOwnershipAsync(library);

        var coveReads = recorded.Where(c => NamesATableCoveOwns(tables, c)).ToList();

        Assert.NotEmpty(coveReads);
        Assert.All(coveReads, c => Assert.Equal(PrincipalKind.System, c.Principal));
        Assert.All(
            recorded.Where(c => c.Principal != PrincipalKind.System),
            c => Assert.False(
                NamesATableCoveOwns(tables, c),
                $"an unelevated command reached a table Cove owns: {c.Sql}"));
        Assert.Equal(PrincipalKind.Anonymous, library.Principals.Current!.Kind);
    }

    private readonly record struct TablesByOwnership(IReadOnlySet<string> Own, IReadOnlySet<string> Cove);

    private static async Task<TablesByOwnership> TablesByOwnershipAsync(LibraryDatabase library)
    {
        HashSet<string> own, cove;
        await using (var db = library.NewContext())
        {
            var byOwnership = db.Model.GetEntityTypes()
                .Select(t => (
                    Own: t.ClrType.Assembly == typeof(Renamer).Assembly,
                    Table: t.GetTableName()))
                .Where(x => x.Table is not null)
                .ToList();

            own = [.. byOwnership.Where(x => x.Own).Select(x => x.Table!)];
            cove = [.. byOwnership.Where(x => !x.Own).Select(x => x.Table!)];
        }

        Assert.NotEmpty(own);
        Assert.NotEmpty(cove);
        return new TablesByOwnership(own, cove);
    }

    // A command that names one of the extension's tables as well still counts.
    private static bool NamesATableCoveOwns(TablesByOwnership tables, LibraryDatabase.ExecutedCommand c) =>
        tables.Cove.Any(table => c.Sql.Contains(table, StringComparison.OrdinalIgnoreCase));

    private static async Task<(RenamerHost ext, FakeStore store)> LoadedExtensionAsync(
        LibraryDatabase library, RenamerOptions options, params string[] libraryRoots)
    {
        var loaded = await ExtensionHarness.CreateOverAsync(library.HostServices(libraryRoots), options);

        library.Principals.Set(CovePrincipal.Anonymous());
        library.CommandsExecuted.Clear();
        return loaded;
    }

    [Fact]
    public async Task TheHooksReads_ExecuteUnderSystem_AndLeaveTheCallersPrincipalBehindThem()
    {
        using var dir = new TempDir();
        await using var library = await LibraryDatabase.CreateAsync();

        string folderPath = dir.Root.Replace('\\', '/');
        int videoId;
        await using (var seed = library.NewContext())
        {
            (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(seed, folderPath, "raw.mkv", "My Film");
        }

        File.WriteAllText(Path.Combine(dir.Root, "raw.mkv"), "bytes");

        // A principal without permissions, and not none: without a principal Cove's filters are off.
        var (ext, _) = await LoadedExtensionAsync(
            library, new RenamerOptions { AutoRenamerOnUpdate = true, FilenameTemplate = "$title" });

        await ext.OnEventAsync(new ExtensionEvent("video.updated", "video", videoId));

        Assert.NotEmpty(library.CommandsExecuted);
        Assert.All(library.CommandsExecuted, c => Assert.Equal(PrincipalKind.System, c.Principal));

        Assert.Equal(PrincipalKind.Anonymous, library.Principals.Current!.Kind);
    }

    // One worker, because LibraryDatabase gives every scope the same SQLite connection.
    private static RenamerOptions TitleOnlyOptions() =>
        new() { FilenameTemplate = "$title", SameVolumeConcurrency = 1 };
}
