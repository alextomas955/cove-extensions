using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Options;

namespace WhisparrSync.Tests.Options;

public sealed class WhisparrSyncOptionsTests
{
    // The address the credential row holds, which is where an address is stored. A save compares
    // what it is given against this to decide whether the record beside it still describes the
    // instance it was written against.
    private const string StoredAddress = "http://whisparr-host:6969/";

    [Fact]
    public void ADefaultRecordHasNoConnection()
        => Assert.Null(new WhisparrSyncOptions().Connection);

    // Record equality compares a list by reference, so a round-trip's fresh list is the case a
    // default implementation would report as changed.
    [Fact]
    public async Task ARoundTripThroughTheStoreReturnsAnEqualRecord()
    {
        var store = new FakeStore();
        var saved = Populated();

        await new OptionsStore(store, NullLogger.Instance).SaveAsync(saved);
        var loaded = await new OptionsStore(store, NullLogger.Instance).LoadAsync();

        Assert.Equal(WhisparrSyncOptions.Persisted(saved), WhisparrSyncOptions.Persisted(loaded));
        Assert.Equal(2, loaded.InstanceSettings.ImportRefusals.Count);
        Assert.Equal(2, loaded.InstanceSettings.ImportRefusals[0].NewestPaths.Count);
    }

    // Storing a spelling rather than an ordinal is what keeps a stored blob readable after a member
    // is inserted into any of these enums.
    [Fact]
    public async Task TheEnumsRoundTripAsStrings()
    {
        var store = new FakeStore();

        await new OptionsStore(store, NullLogger.Instance).SaveAsync(Populated() with
        {
            DefaultMonitorScope = MonitorScope.AllScenes,
            UpgradeBehavior = UpgradeBehavior.Replace,
        });

        var blob = await store.GetAsync(OptionsStore.Key);
        Assert.Contains("\"allScenes\"", blob, StringComparison.Ordinal);
        Assert.Contains("\"replace\"", blob, StringComparison.Ordinal);
        Assert.Contains("\"notFoundUnderAnyRoot\"", blob, StringComparison.Ordinal);
        Assert.Contains("\"ambiguousCandidates\"", blob, StringComparison.Ordinal);
    }

    // A key belongs to a table this record knows nothing about, so a save that rotates one leaves
    // the connection where it was. An address that moves is a different instance, and a mark that
    // survived it would name a position in someone else's past.
    [Fact]
    public void AKeyRotationKeepsTheWatermarkAndAnAddressChangeStartsItAtTheSave()
    {
        var stored = Populated();
        var savedAt = new DateTimeOffset(2026, 12, 18, 9, 30, 0, TimeSpan.Zero);

        var rotated = SettingsProjector.Apply(
            stored,
            new WhisparrSyncSettingsSaveRequest(
                new WhisparrSyncConnectionSaveRequest(
                    "http://whisparr-host:6969", KeyWriteSignal.Replace, "a-new-value")),
            StoredAddress,
            DateTimeOffset.UnixEpoch);

        var moved = SettingsProjector.Apply(
            stored,
            new WhisparrSyncSettingsSaveRequest(
                new WhisparrSyncConnectionSaveRequest(
                    "http://somewhere-else:6969", KeyWriteSignal.Keep, null)),
            StoredAddress,
            savedAt);

        var first = SettingsProjector.Apply(
            new WhisparrSyncOptions(),
            new WhisparrSyncSettingsSaveRequest(
                new WhisparrSyncConnectionSaveRequest(
                    "http://whisparr-host:6969", KeyWriteSignal.Replace, "a-new-value")),
            null,
            savedAt);

        Assert.Equal(Watermark, rotated.Connection?.BackstopWatermarkUtc);
        Assert.Equal(savedAt, moved.Connection?.BackstopWatermarkUtc);
        Assert.Equal(savedAt, first.Connection?.BackstopWatermarkUtc);
    }

    [Fact]
    public void ASavedUpgradeBehaviourIsAppliedAndReadBack()
    {
        var stored = SettingsProjector.Apply(
            new WhisparrSyncOptions(),
            new WhisparrSyncSettingsSaveRequest(null, UpgradeBehavior.Replace),
            null,
            DateTimeOffset.UnixEpoch);

        Assert.Equal(UpgradeBehavior.Replace, stored.UpgradeBehavior);
        Assert.Equal(
            UpgradeBehavior.Replace,
            SettingsProjector.ToView(stored, null).UpgradeBehavior);
    }

    [Fact]
    public void ASavedPerformersChoiceIsAppliedReadBackAndKeptByASaveThatOmitsIt()
    {
        var saved = SettingsProjector.Apply(
            new WhisparrSyncOptions(),
            new WhisparrSyncSettingsSaveRequest(null, PerformersInWhisparr: PerformersInWhisparr.HiddenByWhisparr),
            null,
            DateTimeOffset.UnixEpoch);
        var untouched = SettingsProjector.Apply(
            saved, new WhisparrSyncSettingsSaveRequest(null, UpgradeBehavior.Replace), null, DateTimeOffset.UnixEpoch);

        Assert.Equal(PerformersInWhisparr.HiddenByWhisparr, SettingsProjector.ToView(saved, null).PerformersInWhisparr);
        Assert.Equal(PerformersInWhisparr.HiddenByWhisparr, untouched.PerformersInWhisparr);
    }

    [Fact]
    public void ASavedWebAddressIsReadBackKeptByASaveThatOmitsItAndClearedByABlank()
    {
        var saved = SettingsProjector.Apply(
            new WhisparrSyncOptions(),
            new WhisparrSyncSettingsSaveRequest(null, WebAddress: " https://whisparr.example.net/ "),
            null,
            DateTimeOffset.UnixEpoch);
        var untouched = SettingsProjector.Apply(
            saved, new WhisparrSyncSettingsSaveRequest(null, UpgradeBehavior.Replace), null, DateTimeOffset.UnixEpoch);
        var cleared = SettingsProjector.Apply(
            untouched, new WhisparrSyncSettingsSaveRequest(null, WebAddress: ""), null, DateTimeOffset.UnixEpoch);

        Assert.Equal("https://whisparr.example.net", SettingsProjector.ToView(saved, null).WebAddress);
        Assert.Equal("https://whisparr.example.net", untouched.WhisparrWebAddress);
        Assert.Equal("", cleared.WhisparrWebAddress);
    }

    [Fact]
    public async Task AnEmptyStoreLoadsTheDefaults()
        => Assert.Equal(
            WhisparrSyncOptions.Persisted(new WhisparrSyncOptions()),
            WhisparrSyncOptions.Persisted(await new OptionsStore(new FakeStore(), NullLogger.Instance).LoadAsync()));

    // A value the model cannot bind makes the whole load answer with the defaults object, so a
    // renamed member would discard the user's connection and watermarks with nothing observable
    // happening. The spellings are transcribed by hand from the server's enum, because a list
    // computed from the enum would agree with it whatever it says.
    [Fact]
    public async Task ABlobCarryingEachStoredRefusalCauseBindsRatherThanLoadingTheDefaults()
    {
        var store = new FakeStore();
        await store.SetAsync(
            OptionsStore.Key,
            """
            {
              "Connection": { "RecordedVersion": "5.0.0.320" },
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

        var loaded = await new OptionsStore(store, NullLogger.Instance).LoadAsync();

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

    // A literal rather than something serialized here, so it stays the blob an install holds rather
    // than one this assembly can still describe.
    [Fact]
    public async Task ABlobFromBeforeThisShapeLoadsWithTheNewMembersAtTheirDefaults()
    {
        var store = new FakeStore();
        await store.SetAsync(
            OptionsStore.Key,
            """
            {
              "Connection": {
                "RecordedVersion": "5.0.0.320"
              },
              "PathTranslation": [
                { "CovePrefix": "/media", "WhisparrPrefix": "/data" }
              ],
              "DefaultMonitorScope": "allScenes",
              "CallbackHost": "https://media.example.com/cove"
            }
            """);

        var loaded = await new OptionsStore(store, NullLogger.Instance).LoadAsync();

        Assert.NotNull(loaded.Connection);
        Assert.Equal(MonitorScope.AllScenes, loaded.DefaultMonitorScope);
        Assert.Equal("https://media.example.com/cove", loaded.CallbackHost);

        Assert.Null(loaded.Connection.BackstopWatermarkUtc);
        Assert.Equal(UpgradeBehavior.Add, loaded.UpgradeBehavior);
        Assert.Equal(PerformersInWhisparr.InScenesYouOwn, loaded.PerformersInWhisparr);
        Assert.Equal(
            WhisparrSyncOptions.DefaultBackstopIntervalSeconds, loaded.BackstopIntervalSeconds);
        Assert.Equal(new ImportHealthAggregate(), loaded.ImportHealth);
        Assert.Empty(loaded.InstanceSettings.ImportRefusals);
    }

    [Fact]
    public async Task ABlobNamingTheWiderScopeLoadsAsTheWiderScope()
    {
        var store = new FakeStore();
        await store.SetAsync(OptionsStore.Key, """{"DefaultMonitorScope": "allScenes"}""");

        var load = await new OptionsStore(store, NullLogger.Instance).LoadReportedAsync();

        Assert.True(load.Bound);
        Assert.Equal(MonitorScope.AllScenes, load.Options.DefaultMonitorScope);
    }

    // Choosing the narrow scope wrongly costs one more gesture. Choosing the wide one wrongly marks
    // a whole back catalogue wanted, which spends indexer traffic and disk, and narrowing again does
    // not undo it. So a word the enum does not declare fails the bind, which the store
    // reports so that nothing saves over the stored configuration. The default is the narrower
    // scope. Spellings only: the shared enum converter accepts a JSON number and admits an
    // undefined value, which is true of every enum this product stores.
    [Theory]
    [InlineData("\"somethingElse\"")]
    [InlineData("\"\"")]
    [InlineData("null")]
    public async Task AnUnrecognisedScopeSpellingLoadsAsTheNarrowerScope(string stored)
    {
        var store = new FakeStore();
        await store.SetAsync(
            OptionsStore.Key,
            $$"""{"CallbackHost": "https://media.example.com/cove", "DefaultMonitorScope": {{stored}} }""");

        var load = await new OptionsStore(store, NullLogger.Instance).LoadReportedAsync();

        Assert.Equal(MonitorScope.FutureScenes, load.Options.DefaultMonitorScope);
    }

    // The blob is hand-written, because the point of flooring on the read is that a value which
    // never passed through a save is still floored.
    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(29)]
    public async Task AStoredIntervalBelowTheFloorReadsBackAsTheFloor(int stored)
    {
        var store = new FakeStore();
        await store.SetAsync(OptionsStore.Key, $$"""{ "BackstopIntervalSeconds": {{stored}} }""");

        var loaded = await new OptionsStore(store, NullLogger.Instance).LoadAsync();

        Assert.Equal(stored, loaded.BackstopIntervalSeconds);
        Assert.Equal(TimeSpan.FromSeconds(30), loaded.BackstopInterval);
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("2", 2)]
    [InlineData("29", 29)]
    public void AVariableNamingAShorterFloorShortensIt(string named, int expected)
        => Assert.Equal(expected, WhisparrSyncOptions.ShortenedFloorSeconds(named));

    // Only downward, so nothing an operator sets can make a deployment sweep less often than it
    // does with the variable absent.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("30")]
    [InlineData("900")]
    [InlineData("twenty")]
    [InlineData("2.5")]
    [InlineData("0x2")]
    public void AVariableThatNamesNoShorterFloorLeavesTheStandardOneStanding(string? named)
        => Assert.Equal(
            WhisparrSyncOptions.StandardBackstopIntervalFloorSeconds,
            WhisparrSyncOptions.ShortenedFloorSeconds(named));

    [Fact]
    public async Task AStoredIntervalAboveTheFloorIsHonoured()
    {
        var store = new FakeStore();
        await store.SetAsync(OptionsStore.Key, """{ "BackstopIntervalSeconds": 45 }""");

        Assert.Equal(
            TimeSpan.FromSeconds(45), (await new OptionsStore(store, NullLogger.Instance).LoadAsync()).BackstopInterval);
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

    // The root of a filesystem stays addressable rather than folding into the blank key a delivery
    // with no root uses.
    [Fact]
    public void ARootOfNothingButSeparatorsKeepsOne()
    {
        Assert.Equal("/", ImportRootRefusals.NormaliseRoot("/"));
        Assert.Equal("/", ImportRootRefusals.NormaliseRoot("///"));
        Assert.Equal("", ImportRootRefusals.NormaliseRoot(""));
        Assert.Equal("", ImportRootRefusals.NormaliseRoot(null));
    }

    // A path is shortened where it is stored, so one delivery naming an arbitrarily long path
    // cannot make the whole blob the host serves in one piece too large to serve.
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

    // The ceiling is applied on the read, so a value that never passed through a save is still
    // shortened. Cove's bulk data route writes this blob whole, so an over-long value can arrive
    // without this product having written it. Written as a literal, because the model cannot hold
    // the value the load path is asked to bind.
    [Fact]
    public async Task AnOverLongStoredPathLoadsShortened()
    {
        var store = new FakeStore();
        var stored = new string('x', ImportRefusalEntry.PathMaxLength * 4);
        await store.SetAsync(
            OptionsStore.Key,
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

        var loaded = await new OptionsStore(store, NullLogger.Instance).LoadAsync();

        var entry = Assert.Single(Assert.Single(loaded.InstanceSettings.ImportRefusals).NewestPaths);
        Assert.Equal(ImportRefusalEntry.PathMaxLength, entry.Path.Length);
        Assert.Equal(ImportRefusalCause.Unreadable, entry.Cause);
    }

    // The host's bulk extension-data route writes the whole blob, so the list one entry binds is
    // held to the named size on the way in rather than only where the extension composes an entry.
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

    // Written as a literal because the serializer never emits this shape, and nothing else on the
    // load path reaches it. A property initialiser runs only for an absent key, and the store's
    // non-null restore does not descend into a collection's elements.
    [Fact]
    public async Task AnExplicitlyNullNewestPathsLoadsAsAnEmptyList()
    {
        var store = new FakeStore();
        await store.SetAsync(
            OptionsStore.Key,
            """
            {
              "InstanceSettings": {
                "ImportRefusals": [
                  {
                    "Root": "/whisparr/media",
                    "CountSinceLastSuccess": 2,
                    "NewestPaths": null
                  }
                ]
              }
            }
            """);

        var loaded = await new OptionsStore(store, NullLogger.Instance).LoadAsync();

        var entry = Assert.Single(loaded.InstanceSettings.ImportRefusals);
        Assert.NotNull(entry.NewestPaths);
        Assert.Empty(entry.NewestPaths);

        var refused = ImportRefusalProjector.Refuse(
            loaded.InstanceSettings.ImportRefusals,
            entry.Root,
            "/whisparr/media/scene-a/file.mp4",
            ImportRefusalCause.Unreadable);
        var counted = Assert.Single(refused);
        Assert.Equal(3, counted.CountSinceLastSuccess);
        Assert.Single(counted.NewestPaths);
        Assert.Empty(ImportRefusalProjector.Succeed(refused, entry.Root, "/whisparr/media/scene-a/file.mp4"));

        var line = Assert.Single(
            ImportBannerView.From(loaded.InstanceSettings.ImportRefusals, loaded.ImportHealth).Roots);
        Assert.Equal("/whisparr/media", line.Root);
        Assert.Empty(line.NewestPaths);
    }

    // A version is shortened where it is stored, so an instance at the configured address cannot
    // make the whole blob the host serves in one piece too large to serve. The ordinary reading is
    // the control: a bound that blanked every value would satisfy the length assertions alone.
    [Fact]
    public void AReportedVersionIsShortenedWhereItIsStored()
    {
        var overLong = new WhisparrSyncConnection
        {
            RecordedVersion = new string('x', 256),
        };
        var atTheMaximum = new WhisparrSyncConnection
        {
            RecordedVersion = new string('y', 64),
        };
        var ordinary = new WhisparrSyncConnection { RecordedVersion = "5.0.0.320" };
        var neverRead = new WhisparrSyncConnection();

        Assert.Equal(64, overLong.RecordedVersion?.Length);
        Assert.Equal(64, atTheMaximum.RecordedVersion?.Length);
        Assert.Equal("5.0.0.320", ordinary.RecordedVersion);
        Assert.Null(neverRead.RecordedVersion);
    }

    // The ceiling is applied on the read, as the earlier case records. Written as a literal,
    // because the model cannot hold the value the load path is asked to bind.
    [Fact]
    public async Task AnOverLongStoredVersionLoadsShortened()
    {
        var store = new FakeStore();
        var stored = new string('x', 256);
        await store.SetAsync(
            OptionsStore.Key,
            $$"""
            {
              "Connection": {
                "RecordedVersion": "{{stored}}"
              }
            }
            """);

        var loaded = await new OptionsStore(store, NullLogger.Instance).LoadAsync();

        var connection = loaded.Connection;
        Assert.NotNull(connection);
        Assert.Equal(64, connection.RecordedVersion?.Length);
    }

    // The API key has no home in this record. It is in a table this extension owns, so the host's
    // bulk extension-data route has nothing of it to return.
    [Fact]
    public async Task TheStoredBlobCarriesNothingNamedLikeAKey()
    {
        var store = new FakeStore();
        await new OptionsStore(store, NullLogger.Instance).SaveAsync(Populated());

        var blob = await store.GetAsync(OptionsStore.Key);
        Assert.DoesNotContain("key", blob, StringComparison.OrdinalIgnoreCase);
    }

    private static readonly DateTimeOffset ReachableAt = new(2026, 8, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Watermark = new(2026, 8, 30, 10, 15, 0, TimeSpan.Zero);

    private static WhisparrSyncOptions Populated() => new WhisparrSyncOptions
    {
        Connection = new WhisparrSyncConnection
        {
            RecordedVersion = "5.0.0.320",
            LastReachableAtUtc = ReachableAt,
            BackstopWatermarkUtc = Watermark,
        },
        MetadataProviderEndpoints = new MetadataProviderEndpoints { StashDb = "http://provider.invalid/graphql" },
        CallbackHost = "https://media.example.com/cove",
        UpgradeBehavior = UpgradeBehavior.Add,
        BackstopIntervalSeconds = 600,
        ImportHealth = new ImportHealthAggregate
        {
            RecordsContained = 3,
            LastContainedAtUtc = ReachableAt,
        },
        InstanceSettings = new()
        {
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
