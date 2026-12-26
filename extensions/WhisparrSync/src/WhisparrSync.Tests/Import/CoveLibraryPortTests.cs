using Cove.Core.DTOs;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Import;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Import;

// Over a real relational context rather than the non-relational provider, so the host's own
// indexes, transactions and per-principal query filters are the real ones.
public sealed class CoveLibraryPortTests
{
    private const int ContainedHostImportEventId = 2111;

    private const string ConfiguredEndpoint = "https://stashdb.org/graphql";
    private const string OtherSpelling = "https://api.stashdb.org/graphql";
    private const string RemoteId = "e1a5c0d2-0000-4000-8000-000000000001";

    [Fact]
    public async Task AFileTheLibraryHoldsAnswersItsVideoAndAnUnknownPathAnswersNothing()
    {
        await using var library = await LibraryFixture.CreateAsync();
        var videoId = await library.SeedVideoWithFileAsync("/data/scene.mp4");

        Assert.Equal(videoId, (await library.Port.HeldFileAtAsync("/data/scene.mp4", Ct))?.VideoId);
        Assert.Null(await library.Port.HeldFileAtAsync("/data/unknown.mp4", Ct));
    }

    // Windows and macOS name one file by either spelling and Linux names two, so the platform the case
    // runs on decides which answer is right.
    [Fact]
    public async Task APathInAnotherCaseIsTheSameFileOnlyWhereThePlatformIgnoresCase()
    {
        await using var library = await LibraryFixture.CreateAsync();
        var videoId = await library.SeedVideoWithFileAsync("/data/Studio/scene.mp4");

        Assert.Equal(
            IgnoresCase ? videoId : null,
            (await library.Port.HeldFileAtAsync("/data/studio/Scene.mp4", Ct))?.VideoId);
    }

    // The database folds only ASCII letters, where .NET folds the others too.
    [Theory]
    [InlineData("/data/Café/scene.mp4", true)]
    [InlineData("/data/CAFÉ/scene.mp4", false)]
    [InlineData("/DATA/Café/scene.mp4", false)]
    public async Task AStoredPathWithALetterOutsideAsciiIsHeld(string stored, bool sameSpelling)
    {
        Assert.SkipUnless(sameSpelling || IgnoresCase, "needs a platform whose file names ignore case");
        await using var library = await LibraryFixture.CreateAsync();
        var videoId = await library.SeedVideoWithFileAsync(stored);

        Assert.Equal(
            videoId, (await library.Port.HeldFileAtAsync("/data/Café/scene.mp4", Ct))?.VideoId);
    }

    // The host announces the import before it returns, so Renamer can have renamed the upgrade by the
    // time the earlier file is detached. Detached too, the upgrade would leave the scene with nothing
    // to play.
    [Fact]
    public async Task AnUpgradeRenamedAsSoonAsItWasImportedIsTheFileTheSceneKeeps()
    {
        var host = new TitleFillingScanService { RenamesTo = "A Title.mp4" };
        await using var library = await LibraryFixture.CreateAsync(scan: host);
        host.Library = library;
        var videoId = await library.SeedVideoWithFileAsync("/data/first.mp4", title: "A Title");

        var imported = await library.Port.ImportVideoAsync("/data/second.mp4", videoId, Ct);
        Assert.Equal(
            1, await library.Port.DetachSupersededFilesAsync(videoId, imported.HeldBefore, Ct));

        Assert.Equal("/data/A Title.mp4", await library.PrimaryFilePathOfAsync(videoId));
        Assert.Equal(
            [("/data/A Title.mp4", (int?)videoId), ("/data/first.mp4", null)],
            await library.FilesAsync());
    }

    // The detached state is produced by the product's own write rather than seeded, so what is read
    // back is the state a user reaches under the Replace behaviour. Answering null would send the
    // redelivery to the host's import with no item to attach it to, the one input that import
    // answers by throwing. Over a real relational context, so the file count is the host's own
    // recomputation rather than a value this test supplied.
    [Fact]
    public async Task ADetachLeavesOneFileOnTheItemAndTheDetachedRowIsStillReadAsHeldByTheLibrary()
    {
        await using var library = await LibraryFixture.CreateAsync();
        var videoId = await library.SeedVideoWithFileAsync("/data/first.mp4");
        await library.AttachFileAsync(videoId, "/data/second.mp4");
        Assert.Equal(2, await library.FileCountOfAsync(videoId));

        Assert.Equal(
            1,
            await library.Port.DetachSupersededFilesAsync(
                videoId, [await library.FileIdAtAsync("/data/first.mp4")], Ct));

        Assert.Equal(1, await library.FileCountOfAsync(videoId));
        Assert.Equal(
            [("/data/first.mp4", null), ("/data/second.mp4", (int?)videoId)], await library.FilesAsync());

        var detached = await library.Port.HeldFileAtAsync("/data/first.mp4", Ct);
        Assert.NotNull(detached);
        Assert.Null(detached.VideoId);

        Assert.Equal(videoId, (await library.Port.HeldFileAtAsync("/data/second.mp4", Ct))?.VideoId);
        Assert.Null(await library.Port.HeldFileAtAsync("/data/unknown.mp4", Ct));
    }

    // The host streams an item's primary file. Left on the detached file, the video page has no
    // file to play and the stream route answers 404.
    [Fact]
    public async Task ADetachOfThePrimaryFileMakesTheKeptFileThePrimary()
    {
        await using var library = await LibraryFixture.CreateAsync();
        var videoId = await library.SeedVideoWithFileAsync("/data/first.mp4");
        await library.AttachFileAsync(videoId, "/data/second.mp4");
        Assert.Equal("/data/first.mp4", await library.PrimaryFilePathOfAsync(videoId));

        await library.Port.DetachSupersededFilesAsync(
            videoId, [await library.FileIdAtAsync("/data/first.mp4")], Ct);

        Assert.Equal("/data/second.mp4", await library.PrimaryFilePathOfAsync(videoId));
    }

    [Fact]
    public async Task ADetachThatWouldLeaveTheItemWithNoFileChangesNothing()
    {
        await using var library = await LibraryFixture.CreateAsync();
        var videoId = await library.SeedVideoWithFileAsync("/data/new.mp4");

        Assert.Equal(
            0,
            await library.Port.DetachSupersededFilesAsync(
                videoId, [await library.FileIdAtAsync("/data/new.mp4")], Ct));

        Assert.Equal([("/data/new.mp4", (int?)videoId)], await library.FilesAsync());
    }

    // Ordered rather than whichever row the database answers first, so a second reading of one item
    // names the same folder and an arrival is not placed somewhere new on a redelivery.
    [Fact]
    public async Task TheFilesAnItemHoldsAreAnsweredInPathOrderAndAnItemHoldingNoneAnswersNothing()
    {
        var before = DateTimeOffset.UtcNow;
        await using var library = await LibraryFixture.CreateAsync();
        var videoId = await library.SeedVideoWithFileAsync("/data/second.mp4");
        await library.AttachFileAsync(videoId, "/data/first.mp4");
        var holdingNothing = await library.SeedVideoAsync();

        var held = await library.Port.HeldNamesOfAsync(videoId, Ct);
        Assert.Equal(["/data/first.mp4", "/data/second.mp4"], held.Select(name => name.Path));
        Assert.All(held, name => Assert.InRange(name.AddedAtUtc, before, DateTimeOffset.UtcNow));
        Assert.Empty(await library.Port.HeldNamesOfAsync(holdingNothing, Ct));
    }

    // The host skips a scan target with no file at it, so a scan given the name the file was imported
    // under makes no previews for it.
    [Fact]
    public async Task AFollowUpScanCoversAFileUnderTheNameItWasGivenAfterItsImport()
    {
        var host = new TitleFillingScanService { RenamesTo = "A Title.mp4" };
        await using var library = await LibraryFixture.CreateAsync(scan: host);
        host.Library = library;
        var videoId = await library.SeedVideoWithFileAsync("/data/first.mp4", title: "A Title");
        var imported = await library.Port.ImportVideoAsync("/data/second.mp4", videoId, Ct);

        Assert.True(await library.Port.StartFollowUpScanAsync([Assert.IsType<int>(imported.FileId)], Ct));

        Assert.Equal(["/data/A Title.mp4"], Assert.Single(host.Scans)?.Paths ?? []);
    }

    // A scan of nothing would still wait its turn as an exclusive job.
    [Fact]
    public async Task AFollowUpScanOverFilesTheLibraryNoLongerHoldsStartsNone()
    {
        var host = new TitleFillingScanService();
        await using var library = await LibraryFixture.CreateAsync(scan: host);

        Assert.True(await library.Port.StartFollowUpScanAsync([404], Ct));

        Assert.Empty(host.Scans);
    }

    // Details are applied over a scene's own values, so any one of them keeps a reader's scene from
    // being given the source's record again.
    [Fact]
    public async Task ASceneWithAnyDetailOfItsOwnIsNotReadAsHavingNone()
    {
        await using var library = await LibraryFixture.CreateAsync();
        var bare = await library.SeedVideoWithFileAsync("/data/bare.mp4");
        var titled = await library.SeedVideoWithFileAsync("/data/titled.mp4", title: "A Title");
        var dated = await library.SeedVideoWithFileAsync("/data/dated.mp4", date: new DateOnly(2020, 1, 1));

        Assert.True(await library.Port.HasNoDetailsAsync(bare, Ct));
        Assert.False(await library.Port.HasNoDetailsAsync(titled, Ct));
        Assert.False(await library.Port.HasNoDetailsAsync(dated, Ct));
    }

    // The scan service is a double, because this extension does not reference the assembly the real one
    // lives in. That the real host raises these is proven where the real host runs, in the containerized
    // end-to-end spec.
    [Theory]
    [InlineData(typeof(FileNotFoundException))]
    [InlineData(typeof(InvalidOperationException))]
    public async Task AHostImportThatRaisesIsContainedRatherThanPropagated(Type raised)
    {
        var log = new CapturingLogger<CoveLibraryPortTests>();
        await using var library = await LibraryFixture.CreateAsync(
            scan: new RaisingScanService((Exception)Activator.CreateInstance(raised)!), log: log);

        var imported = await library.Port.ImportVideoAsync("/data/scene.mp4", null, Ct);

        Assert.Equal(LibraryImportOutcome.HostRefused, imported.Outcome);
        Assert.Null(imported.VideoId);
        Assert.Single(log.Entries, entry => entry.EventId == ContainedHostImportEventId);
    }

    // An item with no title shows its file's name. The host names such an item after the upgrade it
    // attaches, which is the old name with a code added where the instance named the two alike, and
    // that name stays once the old file is detached.
    [Fact]
    public async Task AnUpgradeAttachedToAnUntitledItemLeavesItUntitled()
    {
        var host = new TitleFillingScanService();
        await using var library = await LibraryFixture.CreateAsync(scan: host);
        host.Library = library;
        var videoId = await library.SeedVideoWithFileAsync("/data/Some Scene.mp4");

        var imported = await library.Port.ImportVideoAsync("/data/Some Scene (830-2aa86).mp4", videoId, Ct);

        Assert.Equal(LibraryImportOutcome.Registered, imported.Outcome);
        Assert.Equal(videoId, imported.VideoId);
        Assert.Null(await library.TitleOfAsync(videoId));
    }

    // FileNotFoundException is one of the two the host's import raises, and the runtime composes
    // its message from the file name, so the value searched for is not one this test wrote. The
    // line is read as a sink writes it: the rendered message together with the exception.
    [Fact]
    public async Task AContainedHostImportIsLoggedWithoutThePathTheFailureNames()
    {
        const string path = "/data/whisparr-verified/scene.mp4";
        var log = new CapturingLogger<CoveLibraryPortTests>();
        await using var library = await LibraryFixture.CreateAsync(
            scan: new RaisingScanService(new FileNotFoundException(message: null, fileName: path)),
            log: log);

        await library.Port.ImportVideoAsync(path, null, Ct);

        var contained = Assert.Single(log.Entries, entry => entry.EventId == ContainedHostImportEventId);
        Assert.DoesNotContain(path, $"{contained.Message} {contained.Error}", StringComparison.Ordinal);
    }

    // The control for the containment above: without it, a catch of every exception would satisfy the
    // same assertions while hiding a defect.
    [Fact]
    public async Task AnExceptionTheHostImportIsNotKnownToRaiseIsNotContained()
    {
        await using var library = await LibraryFixture.CreateAsync(
            scan: new RaisingScanService(new NotSupportedException()));

        await Assert.ThrowsAsync<NotSupportedException>(
            () => library.Port.ImportVideoAsync("/data/scene.mp4", null, Ct));
    }

    // The stored spelling and the queried one differ, which is why the read goes through the endpoint
    // rule rather than through string equality.
    [Fact]
    public async Task AnIdentifierStoredUnderAnotherSpellingOfTheSourceStillResolves()
    {
        await using var library = await LibraryFixture.CreateAsync();
        var videoId = await library.SeedVideoWithFileAsync("/data/scene.mp4");
        await library.SeedIdentityAsync(videoId, OtherSpelling, RemoteId);

        var resolution = await library.Port.ResolveByRemoteIdAsync(ConfiguredEndpoint, RemoteId, Ct);

        Assert.Equal(videoId, resolution.VideoId);
        Assert.False(resolution.Ambiguous);
    }

    [Fact]
    public async Task ALibraryWithNoIdentityRowsAnswersUnmatchedAndWritesNothing()
    {
        await using var library = await LibraryFixture.CreateAsync();
        await library.SeedVideoWithFileAsync("/data/first.mp4");
        await library.SeedVideoWithFileAsync("/data/second.mp4");

        var resolution = await library.Port.ResolveByRemoteIdAsync(ConfiguredEndpoint, RemoteId, Ct);
        Assert.Null(resolution.VideoId);
        Assert.False(resolution.Ambiguous);

        Assert.Equal(0, await library.IdentityRowCountAsync());
    }

    // The row count either side is what makes this checkable: a read that cached its answer would have
    // to store it.
    [Fact]
    public async Task TwoReadsOfOneMatchAgreeAndNeitherWritesAnything()
    {
        await using var library = await LibraryFixture.CreateAsync();
        var videoId = await library.SeedVideoWithFileAsync("/data/scene.mp4");
        await library.SeedIdentityAsync(videoId, ConfiguredEndpoint, RemoteId);
        var seeded = await library.IdentityRowCountAsync();

        var first = await library.Port.ResolveByRemoteIdAsync(ConfiguredEndpoint, RemoteId, Ct);
        var second = await library.Port.ResolveByRemoteIdAsync(OtherSpelling, RemoteId, Ct);

        Assert.Equal(videoId, first.VideoId);
        Assert.Equal(first.VideoId, second.VideoId);
        Assert.Equal(seeded, await library.IdentityRowCountAsync());
    }

    [Fact]
    public async Task AnIdentifierCarriedByTwoVideosIsRefusedRatherThanAnswered()
    {
        await using var library = await LibraryFixture.CreateAsync();
        var first = await library.SeedVideoWithFileAsync("/data/first.mp4");
        var second = await library.SeedVideoWithFileAsync("/data/second.mp4");
        await library.SeedIdentityAsync(first, ConfiguredEndpoint, RemoteId);
        await library.SeedIdentityAsync(second, OtherSpelling, RemoteId);

        var resolution = await library.Port.ResolveByRemoteIdAsync(ConfiguredEndpoint, RemoteId, Ct);

        Assert.True(resolution.Ambiguous);
        Assert.Null(resolution.VideoId);
    }

    // The two videos share a title, a date and a file name and differ only by identifier. Nothing on
    // the match path may notice any of the three.
    [Fact]
    public async Task TwoVideosWithIdenticalTitlesAndDifferentIdentifiersDoNotMatchEachOther()
    {
        await using var library = await LibraryFixture.CreateAsync();
        var first = await library.SeedVideoWithFileAsync(
            "/data/one/scene.mp4", title: "The Same Title", date: new DateOnly(2020, 1, 1));
        var second = await library.SeedVideoWithFileAsync(
            "/data/two/scene.mp4", title: "The Same Title", date: new DateOnly(2020, 1, 1));
        await library.SeedIdentityAsync(first, ConfiguredEndpoint, RemoteId);
        await library.SeedIdentityAsync(second, ConfiguredEndpoint, "a-different-identifier");

        Assert.Equal(
            first, (await library.Port.ResolveByRemoteIdAsync(ConfiguredEndpoint, RemoteId, Ct)).VideoId);
        Assert.Equal(
            second,
            (await library.Port.ResolveByRemoteIdAsync(ConfiguredEndpoint, "a-different-identifier", Ct)).VideoId);
    }

    [Fact]
    public async Task StampingAVideoThatCarriesNoRowForTheSourceInsertsExactlyOne()
    {
        await using var library = await LibraryFixture.CreateAsync();
        var videoId = await library.SeedVideoWithFileAsync("/data/scene.mp4");

        Assert.True(await library.Port.StampIdentityAsync(videoId, ConfiguredEndpoint, RemoteId, Ct));

        var row = Assert.Single(await library.IdentityRowsAsync());
        Assert.Equal(videoId, row.VideoId);
        Assert.Equal(ConfiguredEndpoint, row.Endpoint);
        Assert.Equal(RemoteId, row.RemoteId);
    }

    // The database has no unique constraint on the video-and-endpoint pair, so this read is the only
    // thing between one source and two rows.
    [Fact]
    public async Task StampingUnderTwoSpellingsOfOneSourceLeavesExactlyOneRowUntouched()
    {
        await using var library = await LibraryFixture.CreateAsync();
        var videoId = await library.SeedVideoWithFileAsync("/data/scene.mp4");

        Assert.True(await library.Port.StampIdentityAsync(videoId, ConfiguredEndpoint, RemoteId, Ct));
        Assert.False(await library.Port.StampIdentityAsync(videoId, OtherSpelling, "a-later-identifier", Ct));

        var row = Assert.Single(await library.IdentityRowsAsync());
        Assert.Equal(ConfiguredEndpoint, row.Endpoint);
        Assert.Equal(RemoteId, row.RemoteId);
    }

    [Fact]
    public async Task AVideoCarryingARowUnderAnotherSpellingIsNotStampedAgainButAnotherSourceIs()
    {
        await using var library = await LibraryFixture.CreateAsync();
        var videoId = await library.SeedVideoWithFileAsync("/data/scene.mp4");
        await library.SeedIdentityAsync(videoId, OtherSpelling, RemoteId);

        Assert.False(
            await library.Port.StampIdentityAsync(videoId, ConfiguredEndpoint, RemoteId, Ct));
        Assert.True(await library.Port.StampIdentityAsync(
            videoId, "https://theporndb.net/graphql", "a-tpdb-identifier", Ct));

        Assert.Equal(2, await library.IdentityRowCountAsync());
    }

    [Fact]
    public async Task TheConfiguredMetadataEndpointsAreReadFromTheHostWithBlanksDropped()
    {
        await using var library = await LibraryFixture.CreateAsync(
            configuredEndpoints: [ConfiguredEndpoint, "   "]);

        Assert.Equal([ConfiguredEndpoint], library.Port.ReadConfiguredMetadataEndpoints());
    }

    [Fact]
    public async Task AnAbsentScanServiceReportsTheHostImportAsUnavailableAndRegistersNothing()
    {
        await using var library = await LibraryFixture.CreateAsync();

        var imported = await library.Port.ImportVideoAsync("/data/scene.mp4", null, Ct);

        Assert.Equal(LibraryImportOutcome.ServiceUnavailable, imported.Outcome);
        Assert.Null(imported.VideoId);
    }

    [Fact]
    public async Task AnAbsentMetadataServiceEnrichesNothingAndDoesNotThrow()
    {
        await using var library = await LibraryFixture.CreateAsync();
        var videoId = await library.SeedVideoWithFileAsync("/data/scene.mp4");

        Assert.False(await library.Port.EnrichAsync(videoId, ConfiguredEndpoint, RemoteId, Ct));
    }

    // The positive control for the case below: without it, a refusal to commit could equally mean the
    // merge is never reached at all.
    [Fact]
    public async Task AMergedRecordThatWasSavedIsAnsweredAsApplied()
    {
        await using var library = await LibraryFixture.CreateAsync(
            configuredEndpoints: [ConfiguredEndpoint],
            metadata: new MergingMetadataServer(video => video.Title = "the source's title"));
        var videoId = await library.SeedVideoWithFileAsync("/data/scene.mp4");

        Assert.True(await library.Port.EnrichAsync(videoId, ConfiguredEndpoint, RemoteId, Ct));
        Assert.Equal("the source's title", await library.TitleOfAsync(videoId));
    }

    // Both halves of the call otherwise reach the caller as one broad catch, which can then only name
    // the source, and here the source applied its record. The record is applied and the connection
    // dropped inside the merge, so there is a real change to commit and no library to commit it to.
    [Fact]
    public async Task ASaveThatFailedAfterTheMergeIsRaisedAsAnUncommittedEnrichment()
    {
        await using var library = await LibraryFixture.CreateAsync(
            configuredEndpoints: [ConfiguredEndpoint]);
        var videoId = await library.SeedVideoWithFileAsync("/data/scene.mp4");
        library.Reconfigure(new MergingMetadataServer(video =>
        {
            video.Title = "the source's title";
            library.DropTheConnection();
        }));

        var raised = await Assert.ThrowsAsync<EnrichmentNotCommittedException>(
            () => library.Port.EnrichAsync(videoId, ConfiguredEndpoint, RemoteId, Ct));

        Assert.NotNull(raised.InnerException);
    }

    // A backstop pass takes every record over one context, so what a failed scene leaves behind meets
    // the save of the next one.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASceneWhoseDetailsCouldNotBeSavedDoesNotFailTheNextOne(bool mergeRaises)
    {
        await using var library = await LibraryFixture.CreateAsync(
            configuredEndpoints: [ConfiguredEndpoint],
            metadata: new MergingMetadataServer(video =>
            {
                video.StudioId = NoSuchStudio;
                if (mergeRaises)
                {
                    throw new HttpRequestException();
                }
            }));
        var failing = await library.SeedVideoWithFileAsync("/data/first.mp4");
        var next = await library.SeedVideoWithFileAsync("/data/second.mp4");
        await Assert.ThrowsAnyAsync<Exception>(
            () => library.Port.EnrichAsync(failing, ConfiguredEndpoint, RemoteId, Ct));

        Assert.True(await library.Port.StampIdentityAsync(next, ConfiguredEndpoint, RemoteId, Ct));

        Assert.Equal(next, Assert.Single(await library.IdentityRowsAsync()).VideoId);
    }

    private const int NoSuchStudio = 99999;

    private static bool IgnoresCase => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class RaisingScanService(Exception raised) : IScanService
    {
        public string StartScan(ScanOperationOptions? options = null) => throw new NotSupportedException();

        public Task<int> ImportDownloadedVideoAsync(string path, int? videoId, CancellationToken ct = default)
            => Task.FromException<int>(raised);

        public Task<int> ImportDownloadedImageAsync(string path, int? imageId, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<int> ImportDownloadedGalleryAsync(string path, int? galleryId, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<int> ImportDownloadedAudioAsync(string path, int? audioId, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<int> ImportDownloadedTextAsync(string path, int? textDocumentId, CancellationToken ct = default)
            => throw new NotSupportedException();
    }

    // What the host's import does with an item it is handed: attach the file, and name the item
    // after the file where its title is blank.
    private sealed class TitleFillingScanService : IScanService
    {
        public LibraryFixture Library { get; set; } = null!;

        // The name another extension gives the file before the import returns.
        public string? RenamesTo { get; init; }

        public List<ScanOperationOptions?> Scans { get; } = [];

        public string StartScan(ScanOperationOptions? options = null)
        {
            Scans.Add(options);
            return "scan";
        }

        public async Task<int> ImportDownloadedVideoAsync(string path, int? videoId, CancellationToken ct = default)
        {
            var item = videoId ?? throw new NotSupportedException();
            var file = await Library.AttachFileAsync(item, path);
            if (RenamesTo is { } renamed)
            {
                await Library.RenameFileAsync(file, renamed);
            }

            if (string.IsNullOrWhiteSpace(await Library.TitleOfAsync(item)))
            {
                await Library.RetitleOutsideTheContextAsync(item, Path.GetFileNameWithoutExtension(path));
            }

            return item;
        }

        public Task<int> ImportDownloadedImageAsync(string path, int? imageId, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<int> ImportDownloadedGalleryAsync(string path, int? galleryId, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<int> ImportDownloadedAudioAsync(string path, int? audioId, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<int> ImportDownloadedTextAsync(string path, int? textDocumentId, CancellationToken ct = default)
            => throw new NotSupportedException();
    }

    // The host's merge mutates the entity it is handed and saves nothing, so what a test does inside
    // apply lands in exactly the window the port then has to commit.
    private sealed class MergingMetadataServer(Action<Video> apply) : IMetadataServerService
    {
        public Task<bool> MergeVideoAsync(
            Video video,
            string endpoint,
            string videoId,
            MetadataServerVideoImportRequestDto? importConfig,
            CancellationToken ct)
        {
            apply(video);
            return Task.FromResult(true);
        }
    }
}
