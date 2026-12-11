using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Connection;

public sealed class StoredConnectionTestTests : IDisposable
{
    private const string StoredAddress = "http://whisparr:6969";
    private const string HeldAddress = "http://whisparr-moved:6969";
    private const string StoredKey = "3f3f3f3f3f3f3f3f3f3f3f3f3f3f3f3f";
    private static readonly DateTimeOffset Verified = new(2026, 5, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly ExtensionTables _tables = new();

    public void Dispose() => _tables.Dispose();

    [Fact]
    public async Task ASuccessfulStoredTestRecordsTheVersionAndWhenItWasVerified()
    {
        var options = await SeededAsync(recordedVersion: null, verifiedAt: null, lastReachableAt: null);
        var instance = StatusRecordingHandler.Reporting("5.0.0.320");
        var runner = NewRunner(instance, options, KeyPort());

        var view = await runner.TestStoredAsync(TestCt);

        Assert.Equal(ConnectionFailureKind.Connected, view.Kind);
        var call = Assert.Single(instance.Calls);
        Assert.Equal(new Uri("http://whisparr:6969/api/v5/system/status"), call.Target);
        Assert.Equal(StoredKey, call.ApiKey);

        var stored = await ConnectionAsync(options);
        Assert.Equal("5.0.0.320", stored.RecordedVersion);
        Assert.Equal(Now, stored.VersionVerifiedAtUtc);
        Assert.Equal(Now, stored.LastReachableAtUtc);
    }

    // Every outbound request resolves its address from the row that holds the key, so the stored
    // test has to probe that address as well. A blob address left behind by a save that moved the
    // instance names a connection nothing sends to, and a success against it would be read as one.
    [Fact]
    public async Task TheStoredTestProbesTheAddressHeldWithTheKey()
    {
        var options = await SeededAsync(recordedVersion: null, verifiedAt: null, lastReachableAt: null);
        var instance = StatusRecordingHandler.Reporting("5.0.0.320");
        var held = _tables.Holding(HeldAddress, StoredKey).Credentials;

        await NewRunner(instance, options, held).TestStoredAsync(TestCt);

        var call = Assert.Single(instance.Calls);
        Assert.Equal(new Uri("http://whisparr-moved:6969/api/v5/system/status"), call.Target);
        Assert.Equal(StoredKey, call.ApiKey);
    }

    // A transient test describes an instance the user may only be considering, so a success there
    // is not a reading of the stored one.
    [Fact]
    public async Task ASuccessfulTransientTestLeavesTheRecordedVersionAlone()
    {
        var options = await SeededAsync("5.0.0.320", Verified, Verified);
        var runner = NewRunner(StatusRecordingHandler.Reporting("5.9.9.9999"), options, KeyPort());

        await runner.TestTransientAsync("http://whisparr-somewhere-else:6969", "another-key", TestCt);

        var stored = await ConnectionAsync(options);
        Assert.Equal("5.0.0.320", stored.RecordedVersion);
        Assert.Equal(Verified, stored.VersionVerifiedAtUtc);
        Assert.Equal(Verified, stored.LastReachableAtUtc);
    }

    // A transient test aimed at the stored address did reach the stored instance, so reachability
    // is true of it. It still read no version of the stored connection.
    [Fact]
    public async Task ATransientTestOfTheStoredAddressRecordsReachabilityOnly()
    {
        var options = await SeededAsync("5.0.0.320", Verified, Verified);
        var runner = NewRunner(StatusRecordingHandler.Reporting("5.9.9.9999"), options, KeyPort());

        await runner.TestTransientAsync(StoredAddress + "/", "a-key-typed-in-the-field", TestCt);

        var stored = await ConnectionAsync(options);
        Assert.Equal(Now, stored.LastReachableAtUtc);
        Assert.Equal("5.0.0.320", stored.RecordedVersion);
        Assert.Equal(Verified, stored.VersionVerifiedAtUtc);
    }

    // An instance that turned the key down was still reached, so the two recorded lines differ.
    [Fact]
    public async Task ARejectedKeyRecordsReachabilityAndLeavesTheVersionReading()
    {
        var options = await SeededAsync("5.0.0.320", Verified, Verified);
        var runner = NewRunner(StatusRecordingHandler.RejectingTheKey(), options, KeyPort());

        var view = await runner.TestStoredAsync(TestCt);

        Assert.Equal(ConnectionFailureKind.KeyRejected, view.Kind);
        var stored = await ConnectionAsync(options);
        Assert.Equal(Now, stored.LastReachableAtUtc);
        Assert.Equal("5.0.0.320", stored.RecordedVersion);
        Assert.Equal(Verified, stored.VersionVerifiedAtUtc);
    }

    [Fact]
    public async Task AnInstanceThatAnsweredNothingRecordsNothing()
    {
        var options = await SeededAsync("5.0.0.320", Verified, Verified);
        var runner = NewRunner(StatusRecordingHandler.ReachingNothing(), options, KeyPort());

        await runner.TestStoredAsync(TestCt);

        var stored = await ConnectionAsync(options);
        Assert.Equal(Verified, stored.LastReachableAtUtc);
        Assert.Equal(Verified, stored.VersionVerifiedAtUtc);
    }

    [Fact]
    public async Task AnUnsetAddressRefusesByNamingTheAddressAndMakesNoRequest()
    {
        var options = await SeededAsync(null, null, null);
        var instance = StatusRecordingHandler.Reporting("5.0.0.320");

        // The row holds the key alone, which is the only way an address can be unset.
        var view = await NewRunner(instance, options, _tables.Holding("", StoredKey).Credentials)
            .TestStoredAsync(TestCt);

        Assert.Equal(ConnectionFailureKind.NotConfigured, view.Kind);
        Assert.Equal(ConnectionSetting.Address, view.MissingSetting);
        Assert.Empty(instance.Calls);
    }

    [Fact]
    public async Task NothingStoredRefusesByNamingTheAddressAndMakesNoRequest()
    {
        var options = new OptionsStore(new FakeStore(), NullLogger.Instance);
        var instance = StatusRecordingHandler.Reporting("5.0.0.320");

        var view = await NewRunner(instance, options, _tables.Credentials)
            .TestStoredAsync(TestCt);

        Assert.Equal(ConnectionSetting.Address, view.MissingSetting);
        Assert.Empty(instance.Calls);
    }

    // The control is the configured pair sent through the same runner afterwards, so the empty call
    // log is evidence rather than the only thing the case could report.
    [Fact]
    public async Task ATransientTestOfAnUnconfiguredPairSendsNothing()
    {
        var options = await SeededAsync(null, null, null);
        var instance = StatusRecordingHandler.Reporting("5.0.0.320");
        var runner = NewRunner(instance, options, KeyPort());

        var view = await runner.TestTransientAsync(" ", " ", TestCt);

        Assert.Empty(instance.Calls);
        Assert.Equal(ConnectionFailureKind.NotConfigured, view.Kind);

        Assert.Equal(
            ConnectionFailureKind.Connected,
            (await runner.TestTransientAsync(StoredAddress, StoredKey, TestCt)).Kind);
        Assert.Single(instance.Calls);
    }

    // A save never stores a blank key, since clearing the key deletes the row, but a hand-edited row
    // can hold one.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task AnUnsetKeyRefusesByNamingTheKeyAndMakesNoRequest(string key)
    {
        var options = await SeededAsync(null, null, null);
        var instance = StatusRecordingHandler.Reporting("5.0.0.320");

        var view = await NewRunner(instance, options, _tables.Holding(StoredAddress, key).Credentials)
            .TestStoredAsync(TestCt);

        Assert.Equal(ConnectionFailureKind.NotConfigured, view.Kind);
        Assert.Equal(ConnectionSetting.ApiKey, view.MissingSetting);
        // The echoed address is the rebuilt form, which is what drops any credentials embedded in it.
        Assert.Equal(StoredAddress + "/", view.Address);
        Assert.Empty(instance.Calls);
    }

    [Theory]
    [InlineData(StoredAddress, StoredAddress + "/", true)]
    [InlineData(StoredAddress, "HTTP://WHISPARR:6969", true)]
    [InlineData(StoredAddress, "  " + StoredAddress + "  ", true)]
    [InlineData(StoredAddress, StoredAddress + ":6970", false)]
    [InlineData(StoredAddress, "https://whisparr-other:6969", false)]
    public void ATrailingSeparatorAndLetterCaseAreNotAChangeOfAddress(
        string stored, string typed, bool same)
        => Assert.Equal(same, ConnectionTester.IsSameAddress(stored, typed));

    // The competing writer is the production secret-position write. It lands on the connection
    // record this path read before it asked the instance anything.
    [Fact]
    public async Task AStoredTestKeepsAWriteCommittedWhileTheProbeWasInFlight()
    {
        var options = await SeededAsync(recordedVersion: null, verifiedAt: null, lastReachableAt: null);
        using var gate = new OptionsWriteGate(NullLogger<OptionsWriteGate>.Instance);
        var instance = StatusRecordingHandler.Reporting(
            "5.0.0.320",
            ct => global::WhisparrSync.WhisparrSync.RecordSecretPositionAsync(
                options, gate, CallbackSecretPosition.OutOfBand, ct));

        var view = await new ConnectionTestRunner(
                instance.Tester(),
                options,
                gate,
                KeyPort(),
                new FixedClock(Now))
            .TestStoredAsync(TestCt);

        Assert.Equal(ConnectionFailureKind.Connected, view.Kind);
        var stored = await ConnectionAsync(options);
        Assert.Equal(CallbackSecretPosition.OutOfBand, stored.LastCallbackSecretPosition);
        Assert.Equal("5.0.0.320", stored.RecordedVersion);
        Assert.Equal(Now, stored.VersionVerifiedAtUtc);
        Assert.Equal(Now, stored.LastReachableAtUtc);
    }

    // Shortening here keeps the one write that records a reading from putting an oversized value
    // in the settings blob.
    [Fact]
    public async Task AnOverLongReportedVersionIsStoredShortened()
    {
        var options = await SeededAsync(recordedVersion: null, verifiedAt: null, lastReachableAt: null);
        var reported = "5." + new string('0', 256);
        var runner = NewRunner(StatusRecordingHandler.Reporting(reported), options, KeyPort());

        await runner.TestStoredAsync(TestCt);

        var stored = await ConnectionAsync(options);
        Assert.Equal(64, stored.RecordedVersion?.Length);
        Assert.Equal(Now, stored.VersionVerifiedAtUtc);
    }

    // A Whisparr of another major answers the same status route, so the refusal rests on the version
    // the tester reads and reports. The version is echoed so the page can say which build answered.
    [Theory]
    [InlineData("3.3.8.1097")]
    [InlineData("2.2.0.231")]
    public async Task AWhisparrOfAnotherMajorIsRefusedAsAVersionNotManaged(string version)
    {
        var view = await ViewOfAsync(version, "develop", "Whisparr");

        Assert.Equal(ConnectionFailureKind.VersionNotManaged, view.Kind);
        Assert.Equal(version, view.Version);
    }

    // An empty name names no application, so the page reports the version rather than an unnamed
    // other application.
    [Fact]
    public async Task AnEmptyApplicationNameNamesNoOtherApplication()
    {
        var view = await ViewOfAsync("4.0", "develop", "");

        Assert.Equal(ConnectionFailureKind.VersionNotManaged, view.Kind);
        Assert.Equal("4.0", view.Version);
        Assert.Null(view.OtherApplication);
    }

    // The instance chooses these three readings, so the projection shortens them. The ordinary
    // document is the control: a projection that dropped all three would satisfy the length
    // assertions on their own.
    [Fact]
    public async Task TheEchoedReadingsAreShortenedWhereTheViewIsProjected()
    {
        var overLong = new string('x', 256);

        var shortened = await ViewOfAsync("3." + overLong, overLong, overLong);

        Assert.Equal(64, shortened.Version?.Length);
        Assert.Equal(64, shortened.Branch?.Length);
        Assert.Equal(64, shortened.OtherApplication?.Length);

        var ordinary = await ViewOfAsync("5.0.0.320", "develop", "Radarr");

        Assert.Equal("5.0.0.320", ordinary.Version);
        Assert.Equal("develop", ordinary.Branch);
        Assert.Equal("Radarr", ordinary.OtherApplication);
    }

    // The competing writer here is a settings save that moved the address. The probe answered about
    // the instance the row named when it started, so none of its readings describes the instance
    // the record now names.
    [Fact]
    public async Task AStoredTestWhoseAddressMovedUnderTheProbeRecordsNoneOfWhatItRead()
    {
        var options = await SeededAsync(null, null, null);
        var credentials = KeyPort();
        var instance = StatusRecordingHandler.Reporting(
            "5.0.0.320",
            ct => credentials.ApplyAsync(CredentialWrite.Keep, HeldAddress, Now, ct));

        var view = await NewRunner(instance, options, credentials).TestStoredAsync(TestCt);

        // The view reports the probe that was made; it is only the record that is withheld.
        Assert.Equal(ConnectionFailureKind.Connected, view.Kind);
        var stored = await ConnectionAsync(options);
        Assert.Null(stored.RecordedVersion);
        Assert.Null(stored.VersionVerifiedAtUtc);
        Assert.Null(stored.LastReachableAtUtc);
    }

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // Driven through the real tester over the recording client seam, so the projection under test
    // is the one the route reaches rather than a view a double assembled.
    private static async Task<ConnectionTestView> ViewOfAsync(
        string version, string branch, string appName)
    {
        var handler = BodyRecordingHandler.Answering(
            HttpStatusCode.OK,
            $$"""
            { "appName": "{{appName}}", "version": "{{version}}", "branch": "{{branch}}" }
            """);
        using var http = new HttpClient(handler);
        WhisparrTransport.Configure(http);

        return await new ConnectionTester(
                TestWhisparrClient.TransportOver(http, handler),
                NullLogger<ConnectionTester>.Instance)
            .TestAsync(StoredAddress, StoredKey, TestCt);
    }

    private static ConnectionTestRunner NewRunner(
        StatusRecordingHandler instance,
        OptionsStore options,
        CredentialPort credentials)
        => new(
            instance.Tester(),
            options,
            new OptionsWriteGate(NullLogger<OptionsWriteGate>.Instance),
            credentials,
            new FixedClock(Now));

    private CredentialPort KeyPort() => _tables.Holding(StoredAddress, StoredKey).Credentials;

    private static async Task<WhisparrSyncConnection> ConnectionAsync(OptionsStore options)
    {
        var connection = (await options.LoadAsync(TestCt)).Connection;
        Assert.NotNull(connection);
        return connection;
    }

    private static async Task<OptionsStore> SeededAsync(
        string? recordedVersion,
        DateTimeOffset? verifiedAt,
        DateTimeOffset? lastReachableAt)
    {
        var options = new OptionsStore(new FakeStore(), NullLogger.Instance);
        await options.SaveAsync(
            new WhisparrSyncOptions
            {
                Connection = new WhisparrSyncConnection
                {
                    RecordedVersion = recordedVersion,
                    VersionVerifiedAtUtc = verifiedAt,
                    LastReachableAtUtc = lastReachableAt,
                },
            },
            TestCt);

        return options;
    }
}
