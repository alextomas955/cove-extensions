using Cove.Core.Auth;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Elevation;

public sealed class RequestPathPrincipalTests
{
    [Fact]
    public async Task Undo_RunsEveryCommandUnderTheCallersPrincipal_NotSystem()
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

        var ext = await LoadedExtensionAsync(library);

        // The undo needs a batch to restore. DetachedElevationTests covers the rename itself.
        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [videoId], new FakeJobProgress(), default);
        Assert.True(File.Exists(Path.Combine(dir.Root, "My Film.mkv")));

        var caller = Caller(Permissions.VideosRead, Permissions.VideosWrite);
        library.Principals.Set(caller);
        library.CommandsExecuted.Clear();

        await ext.UndoAsync(library.Principals, library.Authorization, default);

        AssertRanEntirelyAsTheCaller(library);

        Assert.True(File.Exists(Path.Combine(dir.Root, "raw.mkv")));
    }

    [Fact]
    public async Task ScanRows_RunsEveryCommandUnderTheCallersPrincipal_NotSystem()
    {
        using var dir = new TempDir();
        await using var library = await LibraryDatabase.CreateAsync();

        string folderPath = dir.Root.Replace('\\', '/');
        await using (var seed = library.NewContext())
        {
            await ExecutorTestSeed.SeedVideoAsync(seed, folderPath, "raw.mkv", "My Film");
        }

        var ext = await LoadedExtensionAsync(library);

        library.Principals.Set(Caller(Permissions.VideosRead));
        library.CommandsExecuted.Clear();

        await ext.ScanRowsAsync(null, library.Principals, default);

        AssertRanEntirelyAsTheCaller(library);
    }

    [Fact]
    public async Task LastBatch_RunsEveryCommandUnderTheCallersPrincipal_NotSystem()
    {
        await using var library = await LibraryDatabase.CreateAsync();
        var ext = await LoadedExtensionAsync(library);

        library.Principals.Set(Caller(Permissions.VideosRead));
        library.CommandsExecuted.Clear();

        await ext.LastBatchAsync(default);

        AssertRanEntirelyAsTheCaller(library);
    }

    private static void AssertRanEntirelyAsTheCaller(LibraryDatabase library)
    {
        var recorded = library.CommandsExecuted.ToList();

        Assert.NotEmpty(recorded);
        Assert.All(recorded, c => Assert.Equal(PrincipalKind.User, c.Principal));
    }

    private static CovePrincipal Caller(params string[] permissions) => new()
    {
        UserId = 1,
        Username = "caller",
        Kind = PrincipalKind.User,
        Roles = new HashSet<string>(),
        Permissions = new HashSet<string>(permissions),
    };

    private static async Task<RenamerHost> LoadedExtensionAsync(LibraryDatabase library) =>
        (await ExtensionHarness.CreateOverAsync(
            library.HostServices(),
            new RenamerOptions { FilenameTemplate = "$title", SameVolumeConcurrency = 1 })).Extension;
}
