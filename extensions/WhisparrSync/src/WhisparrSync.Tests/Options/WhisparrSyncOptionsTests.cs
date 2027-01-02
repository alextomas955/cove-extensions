using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Paths;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Options;

public sealed class WhisparrSyncOptionsTests
{
    [Fact]
    public void ADefaultRecordHasNoConnection()
        => Assert.Null(new WhisparrSyncOptions().Connection);

    // Compared member by member: put through the serializer, a member it leaves out would be absent from
    // both sides.
    [Fact]
    public async Task EveryMemberIsReadBackAsItWasStored()
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);
        var saved = Populated();

        await host.StoreOptionsAsync(saved);
        var loaded = await host.StoredOptionsAsync();

        Assert.Equivalent(saved, loaded, strict: true);
    }

    // Stored as an ordinal, a blob would mean something else once a member is inserted into one of
    // these enums.
    [Fact]
    public async Task TheEnumsRoundTripAsStrings()
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);

        await host.StoreOptionsAsync(Populated());

        var blob = await host.StoredBlobAsync();
        Assert.Contains("\"replace\"", blob, StringComparison.Ordinal);
        Assert.Contains("\"notFoundUnderAnyRoot\"", blob, StringComparison.Ordinal);
        Assert.Contains("\"ambiguousCandidates\"", blob, StringComparison.Ordinal);
        Assert.Contains("\"nothingResolved\"", blob, StringComparison.Ordinal);
    }

    // An address that moves is a different Whisparr, and a kept mark would name a position in the
    // history of the old one.
    [Theory]
    [InlineData(true, WhisparrDouble.Address, false)]
    [InlineData(true, "http://somewhere-else:6969", true)]
    [InlineData(false, WhisparrDouble.Address, true)]
    public async Task AKeyRotationKeepsTheWatermarkAndAnAddressChangeStartsItAtTheSave(
        bool connected, string address, bool startsAtTheSave)
    {
        var savedAt = new DateTimeOffset(2026, 12, 18, 9, 30, 0, TimeSpan.Zero);
        await using var host = await WhisparrSyncHost.StartAsync(connected, new MovableClock(savedAt));
        if (connected)
        {
            await host.StoreOptionsAsync(Populated());
        }

        await SaveAsync(host, new WhisparrSyncSettingsSaveRequest(
            new WhisparrSyncConnectionSaveRequest(address, KeyWriteSignal.Replace, "a-new-value")));

        Assert.Equal(
            startsAtTheSave ? savedAt.AddMinutes(-5) : Watermark,
            (await host.StoredOptionsAsync()).Connection?.BackstopWatermarkUtc);
    }

    [Fact]
    public async Task EachSavedChoiceIsReadBackAndKeptByASaveThatOmitsIt()
    {
        await using var host = await WhisparrSyncHost.StartAsync();

        await SaveAsync(host, new WhisparrSyncSettingsSaveRequest(null, WebAddress: " https://whisparr.example.net/ "));
        await SaveAsync(host, new WhisparrSyncSettingsSaveRequest(null, UpgradeBehavior.Replace));
        await SaveAsync(host, new WhisparrSyncSettingsSaveRequest(
            null, PerformersInWhisparr: PerformersInWhisparr.HiddenByWhisparr));

        var read = await host.GetAsync<WhisparrSyncSettingsView>("settings");
        Assert.Equal(UpgradeBehavior.Replace, read.UpgradeBehavior);
        Assert.Equal(PerformersInWhisparr.HiddenByWhisparr, read.PerformersInWhisparr);
        Assert.Equal("https://whisparr.example.net", read.WebAddress);

        await SaveAsync(host, new WhisparrSyncSettingsSaveRequest(null, WebAddress: ""));
        read = await host.GetAsync<WhisparrSyncSettingsView>("settings");
        Assert.Equal(
            (UpgradeBehavior.Replace, PerformersInWhisparr.HiddenByWhisparr, ""),
            (read.UpgradeBehavior, read.PerformersInWhisparr, read.WebAddress));
    }

    [Fact]
    public async Task AnEmptyStoreLoadsTheDefaults()
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);

        Assert.Null(await host.StoredBlobAsync());
        Assert.Equal(
            WhisparrSyncOptions.Persisted(new WhisparrSyncOptions()),
            WhisparrSyncOptions.Persisted(await host.StoredOptionsAsync()));
    }

    // One value the model cannot bind makes the whole load answer with the defaults, so a renamed
    // member would discard the user's connection and marks with no error. The spellings are written
    // out by hand, because a list computed from the enum would agree with it.
    [Fact]
    public async Task ABlobCarryingEachStoredRefusalCauseBindsRatherThanLoadingTheDefaults()
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);
        await host.StoreBlobAsync(
            """
            {
              "Connection": { "BackstopWatermarkUtc": "2026-08-30T10:15:00+00:00" },
              "InstanceSettings": {
                "ImportRefusals": [
                  {
                    "Root": "/whisparr-media",
                    "CountSinceLastSuccess": 3,
                    "NewestPaths": [
                      { "Path": "/whisparr-media/a.mp4", "Cause": "notFoundUnderAnyRoot" },
                      { "Path": "/whisparr-media/b.mp4", "Cause": "ambiguousCandidates" },
                      { "Path": "/whisparr-media/c.mp4", "Cause": "unreadable" }
                    ]
                  }
                ]
              }
            }
            """);

        var loaded = await host.StoredOptionsAsync();

        Assert.NotEqual(new WhisparrSyncOptions(), loaded);
        Assert.NotNull(loaded.Connection);
        Assert.Equal(
            [
                ImportRefusalCause.NotFoundUnderAnyRoot,
                ImportRefusalCause.AmbiguousCandidates,
                ImportRefusalCause.Unreadable,
            ],
            Assert.Single(loaded.InstanceSettings.ImportRefusals).NewestPaths.Select(entry => entry.Cause));
    }

    // Both lists shorten themselves as they are set, which a null would stop.
    [Fact]
    public async Task ANullInsideAStoredEntryCostsThatMemberAndTheSettingsAreStillServed()
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);
        await host.StoreBlobAsync(
            """
            {
              "WhisparrWebAddress": "https://whisparr.example.net",
              "InstanceSettings": {
                "OutboundMappings": [{ "CoveRoot": "/cove/media", "InstanceRoot": null }],
                "OutboundRefusals": [{ "Root": "/cove/archive", "PathsTried": null }],
                "ImportRefusals": [
                  { "Root": "/a", "CountSinceLastSuccess": 2, "NewestPaths": null },
                  { "Root": "/b", "CountSinceLastSuccess": 1, "NewestPaths": [null, { "Path": null }] }
                ]
              }
            }
            """);

        var served = await host.GetAsync<WhisparrSyncSettingsView>("settings");

        Assert.Equal("https://whisparr.example.net", served.WebAddress);
        var stored = (await host.StoredOptionsAsync()).InstanceSettings;
        Assert.Equal("", Assert.Single(stored.OutboundMappings).InstanceRoot);
        Assert.Empty(Assert.Single(stored.OutboundRefusals).PathsTried);
        Assert.Equal([("/a", 2), ("/b", 1)], stored.ImportRefusals.Select(line => (line.Root, line.CountSinceLastSuccess)));
        Assert.Equal([[], [""]], stored.ImportRefusals.Select(line => line.NewestPaths.Select(entry => entry.Path)));
    }

    [Fact]
    public void ARootIsHeldUnderOneSpellingWhateverSeparatorItArrivesWith()
    {
        var bare = new ImportRootRefusals { Root = "/whisparr/media", CountSinceLastSuccess = 1 };
        var trailing = new ImportRootRefusals { Root = "/whisparr/media/", CountSinceLastSuccess = 1 };
        var backslash = new ImportRootRefusals { Root = @"C:\whisparr\media\", CountSinceLastSuccess = 1 };

        Assert.Equal(bare.Root, trailing.Root);
        Assert.Equal("/whisparr/media", trailing.Root);
        Assert.Equal(@"C:\whisparr\media", backslash.Root);
    }

    // A blank key is what a delivery with no root uses.
    [Fact]
    public void ARootOfNothingButSeparatorsKeepsOne()
    {
        Assert.Equal("/", PathText.NormaliseRoot("/"));
        Assert.Equal("/", PathText.NormaliseRoot("///"));
        Assert.Equal("", PathText.NormaliseRoot(""));
        Assert.Equal("", PathText.NormaliseRoot(null));
    }

    // Cove serves the whole blob in one piece, so one long path could make it too large to serve.
    [Fact]
    public void AReportedPathIsShortenedWhereItIsStored()
    {
        var overLong = new ImportRefusalEntry
        {
            Path = new string('x', ImportRefusalEntry.PathMaxLength * 4),
        };
        var atTheMaximum = new ImportRefusalEntry
        {
            Path = new string('y', ImportRefusalEntry.PathMaxLength),
        };
        var underIt = new ImportRefusalEntry { Path = "/whisparr/media/scene-a/file.mp4" };

        Assert.Equal(ImportRefusalEntry.PathMaxLength, overLong.Path.Length);
        Assert.Equal(ImportRefusalEntry.PathMaxLength, atTheMaximum.Path.Length);
        Assert.Equal("/whisparr/media/scene-a/file.mp4", underIt.Path);
    }

    // The limit is applied on the read too, because Cove's bulk data route can store a blob this
    // extension did not write. Written as a literal, because the model cannot hold the value.
    [Fact]
    public async Task AnOverLongStoredPathLoadsShortened()
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);
        var stored = new string('x', ImportRefusalEntry.PathMaxLength * 4);
        await host.StoreBlobAsync(
            $$"""
            {
              "InstanceSettings": {
                "ImportRefusals": [
                  {
                    "Root": "/whisparr/media",
                    "CountSinceLastSuccess": 1,
                    "NewestPaths": [
                      { "Path": "{{stored}}", "Cause": "unreadable" }
                    ]
                  }
                ]
              }
            }
            """);

        var loaded = await host.StoredOptionsAsync();

        var entry = Assert.Single(Assert.Single(loaded.InstanceSettings.ImportRefusals).NewestPaths);
        Assert.Equal(ImportRefusalEntry.PathMaxLength, entry.Path.Length);
        Assert.Equal(ImportRefusalCause.Unreadable, entry.Cause);
    }

    // Cove's bulk data route writes the whole blob, so the list one entry binds is bounded on the
    // way in too.
    [Fact]
    public void TheNewestPathsOneEntryKeepsAreBoundedByTheNamedConstant()
    {
        var entry = new ImportRootRefusals
        {
            Root = "/whisparr/media",
            CountSinceLastSuccess = 20,
            NewestPaths =
            [
                .. Enumerable.Range(0, 20).Select(index => new ImportRefusalEntry
                {
                    Path = $"/whisparr/media/{index}.mp4",
                    Cause = ImportRefusalCause.Unreadable,
                }),
            ],
        };

        Assert.Equal(ImportRootRefusals.NewestPathsKept, entry.NewestPaths.Count);
        Assert.Equal("/whisparr/media/0.mp4", entry.NewestPaths[0].Path);
    }

    // Whatever answers at the configured address chooses the version, and it could make the blob
    // too large to serve. The ordinary version shows that the bound does not blank every value.
    [Fact]
    public void AReportedVersionIsShortenedWhereItIsStored()
    {
        var overLong = NamingTheVersion(new string('x', 256));
        var atTheMaximum = NamingTheVersion(new string('y', 64));
        var ordinary = NamingTheVersion("5.0.0.320");

        Assert.Equal(64, overLong.RecordedVersion?.Length);
        Assert.Equal(64, atTheMaximum.RecordedVersion?.Length);
        Assert.Equal("5.0.0.320", ordinary.RecordedVersion);
    }

    // Written as a literal, because the model cannot hold the value.
    [Fact]
    public async Task AnOverLongStoredVersionLoadsShortened()
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);
        var stored = new string('x', 256);
        await host.StoreBlobAsync(
            $$"""
            {
              "Connection": {
                "BackstopWatermarkUtc": "2026-08-30T10:15:00+00:00",
                "RecordedVersion": "{{stored}}"
              }
            }
            """);

        var loaded = await host.StoredOptionsAsync();

        var connection = loaded.Connection;
        Assert.NotNull(connection);
        Assert.Equal(64, connection.RecordedVersion?.Length);
    }

    // Cove's bulk data route returns this record to any account that may configure an extension.
    [Fact]
    public async Task TheStoredBlobCarriesNothingNamedLikeAKey()
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);
        await host.StoreOptionsAsync(Populated());
        await SaveAsync(host, new WhisparrSyncSettingsSaveRequest(
            new WhisparrSyncConnectionSaveRequest(WhisparrDouble.Address, KeyWriteSignal.Replace, "a-new-value")));

        var blob = Assert.Single((await host.Store.GetAllAsync()).Values);
        Assert.DoesNotContain("key", blob, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("a-new-value", blob, StringComparison.Ordinal);
    }

    private static Task<WhisparrSyncSettingsSaveResult> SaveAsync(
        WhisparrSyncHost host, WhisparrSyncSettingsSaveRequest save)
        => host.PutAsync<WhisparrSyncSettingsSaveResult>("settings", save);

    private static WhisparrSyncConnection NamingTheVersion(string version)
        => new() { BackstopWatermarkUtc = Watermark, RecordedVersion = version };

    private static readonly DateTimeOffset ReachableAt = new(2026, 8, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Watermark = new(2026, 8, 30, 10, 15, 0, TimeSpan.Zero);

    // None of them is at its default.
    private static WhisparrSyncOptions Populated() => new()
    {
        Connection = new WhisparrSyncConnection
        {
            RecordedVersion = "5.0.0.320",
            LastReachableAtUtc = ReachableAt,
            CallbackRegistration = RegistrationStatus.Registered,
            RenamingTurnedOff = new() { Movies = true, Scenes = true, Folders = true, Acknowledged = true },
            LastCallbackSecretPosition = CallbackSecretPosition.OutOfBand,
            LastImportAtUtc = ReachableAt.AddMinutes(1),
            BackstopWatermarkUtc = Watermark,
            BackstopNewestRecordId = 5_000_000_000,
            LastLibrarySyncAtUtc = ReachableAt.AddMinutes(2),
            LibrarySyncIsUnfinished = true,
            ChosenQualityProfile = new() { Address = WhisparrDouble.Address, Id = 4, Name = "HD-1080p" },
        },
        CallbackHost = "https://media.example.com/cove",
        UpgradeBehavior = UpgradeBehavior.Replace,
        PerformersInWhisparr = PerformersInWhisparr.InEveryScene,
        WhisparrWebAddress = "https://whisparr.example.net",
        RecordsContained = 3,
        LinkAfterScan = new()
        {
            SinceUtc = ReachableAt.AddMinutes(4),
            AddsMissing = true,
            Files = new()
            {
                AddedAtUtc = ReachableAt.AddMinutes(3),
                FileId = 71,
                FailedAt = new() { Unread = "scene-a", Runs = 1 },
            },
            Identified = new() { RowId = 72, FailedAt = new() { Unread = "scene-b", Runs = 2 } },
        },
        InstanceSettings = new()
        {
            OutboundMappings = [new() { CoveRoot = "/cove/media", InstanceRoot = "/whisparr/media" }],
            OutboundRefusals =
            [
                new()
                {
                    Root = "/cove/archive",
                    Refusal = FolderAgreementRefusal.NothingResolved,
                    PathsTried = ["/whisparr/media/scene-a/file.mp4"],
                },
            ],
            ImportRefusals =
            [
                new ImportRootRefusals
                {
                    Root = "/whisparr/media",
                    CountSinceLastSuccess = 3,
                    NewestPaths =
                    [
                        new ImportRefusalEntry
                        {
                            Path = "/whisparr/media/scene-b/file.mp4",
                            Cause = ImportRefusalCause.NotFoundUnderAnyRoot,
                            Delivery = new()
                            {
                                Source = MetadataSource.ThePornDb,
                                RemoteId = "scene-b",
                                ReportedSize = 5_000_000_000,
                            },
                        },
                        new ImportRefusalEntry
                        {
                            Path = "/whisparr/media/scene-a/file.mp4",
                            Cause = ImportRefusalCause.AmbiguousCandidates,
                        },
                    ],
                },
                new ImportRootRefusals
                {
                    Root = "/whisparr/archive",
                    CountSinceLastSuccess = 1,
                    NewestPaths =
                    [
                        new ImportRefusalEntry
                        {
                            Path = "/whisparr/archive/scene-c/file.mp4",
                            Cause = ImportRefusalCause.Unreadable,
                        },
                    ],
                },
            ],
        },
    };
}
