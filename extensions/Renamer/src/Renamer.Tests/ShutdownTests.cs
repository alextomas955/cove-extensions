using Cove.Core.Events;
using Cove.Core.Interfaces;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests;

public sealed class ShutdownTests
{
    [Fact]
    public async Task Shutdown_CancelsTheJobsOfThisExtension_AndNoOther()
    {
        var jobs = new RecordingJobService(
            null, null, Job("mine", "ext:com.alextomas955.renamer:rename"), Job("other", "ext:com.example.other:rename"));
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (ext, _) = await ExtensionHarness.CreateOverAsync(
            new ServiceCollection()
                .AddSingleton<DbContext>(db)
                .AddSingleton<IEventBus>(new CapturingEventBus())
                .AddSingleton<IJobService>(jobs)
                .AddExtensionScopes(),
            new RenamerOptions());

        await ext.ShutdownAsync();

        Assert.Equal(["mine"], jobs.Cancelled);
    }

    // Cove can turn an extension off and on again without a new instance.
    [Fact]
    public async Task Shutdown_StopsARunningAutoRename_AndALaterUpdateIsRenamed()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (folderId, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(
            db, dir.Root.Replace('\\', '/'), "raw.mkv", "My Film");
        await ExecutorTestSeed.SeedAdditionalFileAsync(db, folderId, videoId, "raw.mp4");
        dir.Touch("raw.mkv", "one");
        dir.Touch("raw.mp4", "two");
        RenamerHost? ext = null;
        var bus = new CapturingEventBus();
        bus.OnPublish = () =>
        {
            bus.OnPublish = null;
            ext!.ShutdownAsync().GetAwaiter().GetResult();
        };
        (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(
            db, new RenamerOptions { AutoRenamerOnUpdate = true, FilenameTemplate = "$title" }, bus);
        var edit = new ExtensionEvent("video.updated", "video", videoId);

        await ext.OnEventAsync(edit);
        Assert.Equal(["My Film.mkv", "raw.mp4"], NamesIn(dir));

        await ext.OnEventAsync(edit);
        Assert.Equal(["My Film.mkv", "My Film.mp4"], NamesIn(dir));
    }

    private static JobInfo Job(string id, string type)
        => new(id, type, "", JobStatus.Running, 0, null, DateTime.UnixEpoch, null, null);

    private static IEnumerable<string?> NamesIn(TempDir dir)
        => Directory.GetFiles(dir.Root).Select(Path.GetFileName).Order(StringComparer.Ordinal);
}
