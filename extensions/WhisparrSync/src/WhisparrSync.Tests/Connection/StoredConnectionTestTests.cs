using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Connection;

public sealed class StoredConnectionTestTests
{
    private const string StoredAddress = "http://whisparr:6969";
    private const string HeldAddress = "http://whisparr-moved:6969";
    private const string StoredKey = "3f3f3f3f3f3f3f3f3f3f3f3f3f3f3f3f";
    private static readonly DateTimeOffset Verified = new(2026, 5, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly string Registered = RegisteringInstance.ListHolding(
        "http://cove:5073/api/extensions/com.alextomas955.whisparrsync/callback");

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
        var held = new RecordingCredentialPort().Holding(HeldAddress, StoredKey);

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
        var view = await NewRunner(
                instance,
                options,
                new RecordingCredentialPort().Holding(StoredKey))
            .TestStoredAsync(TestCt);

        Assert.Equal(ConnectionFailureKind.NotConfigured, view.Kind);
        Assert.Equal(ConnectionSetting.Address, view.MissingSetting);
        Assert.Empty(instance.Calls);
    }

    [Fact]
    public async Task NothingStoredRefusesByNamingTheAddressAndMakesNoRequest()
    {
        var options = new OptionsStore(new FakeStore());
        var instance = StatusRecordingHandler.Reporting("5.0.0.320");

        var view = await NewRunner(instance, options, new RecordingCredentialPort())
            .TestStoredAsync(TestCt);

        Assert.Equal(ConnectionSetting.Address, view.MissingSetting);
        Assert.Empty(instance.Calls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task AnUnsetKeyRefusesByNamingTheKeyAndMakesNoRequest(string? key)
    {
        var options = await SeededAsync(null, null, null);
        var instance = StatusRecordingHandler.Reporting("5.0.0.320");

        var view = await NewRunner(
                instance,
                options,
                WithRawKey(
                    new RecordingCredentialPort().Holding(StoredAddress, StoredKey),
                    key))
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
        using var gate = new OptionsWriteGate();
        var instance = StatusRecordingHandler.Reporting(
            "5.0.0.320",
            ct => global::WhisparrSync.WhisparrSync.RecordSecretPositionAsync(
                options, gate, CallbackSecretPosition.OutOfBand, ct));

        var view = await new ConnectionTestRunner(
                instance.Tester(),
                options,
                gate,
                KeyPort(),
                new NotificationPort(Listing(Registered).Bound, NullLogger<NotificationPort>.Instance),
                new FixedClock(Now),
                NullLogger<ConnectionTestRunner>.Instance)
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
        var reported = "5." + new string('0', WhisparrSyncConnection.RecordedVersionMaxLength * 4);
        var runner = NewRunner(StatusRecordingHandler.Reporting(reported), options, KeyPort());

        await runner.TestStoredAsync(TestCt);

        var stored = await ConnectionAsync(options);
        Assert.Equal(
            WhisparrSyncConnection.RecordedVersionMaxLength,
            stored.RecordedVersion?.Length);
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
        var overLong = new string('x', ConnectionTester.ReportedNameMaxLength * 4);

        var shortened = await ViewOfAsync("3." + overLong, overLong, overLong);

        Assert.Equal(
            WhisparrSyncConnection.RecordedVersionMaxLength, shortened.Version?.Length);
        Assert.Equal(ConnectionTester.ReportedNameMaxLength, shortened.Branch?.Length);
        Assert.Equal(ConnectionTester.ReportedNameMaxLength, shortened.OtherApplication?.Length);

        var ordinary = await ViewOfAsync("5.0.0.320", "develop", "Radarr");

        Assert.Equal("5.0.0.320", ordinary.Version);
        Assert.Equal("develop", ordinary.Branch);
        Assert.Equal("Radarr", ordinary.OtherApplication);
    }

    // The instance is the only thing that says whether it still holds the registration, and a reset
    // or a hand-deleted connection leaves the stored answer saying it does. The page's own load asks
    // nothing on purpose, so this gesture is where the correction has to happen; without it the user
    // is told imports are arriving while none can.
    [Fact]
    public async Task AStoredTestRecordsThatTheInstanceNoLongerHoldsTheRegistration()
    {
        var options = await SeededAsync(
            "5.0.0.320", Verified, Verified, registration: RegistrationStatus.Registered);
        var notifications = Listing("[]");

        await NewRunner(
                StatusRecordingHandler.Reporting("5.0.0.320"), options, KeyPort(), notifications)
            .TestStoredAsync(TestCt);

        Assert.Equal(new Uri(StoredAddress + "/"), Assert.Single(notifications.Bindings).BaseAddress);
        var stored = await ConnectionAsync(options);
        Assert.Equal(RegistrationStatus.NotRegistered, stored.CallbackRegistration);
    }

    [Fact]
    public async Task AStoredTestRecordsARegistrationTheInstanceHolds()
    {
        var options = await SeededAsync(null, null, null);

        await NewRunner(
                StatusRecordingHandler.Reporting("5.0.0.320"),
                options,
                KeyPort(),
                Listing(Registered))
            .TestStoredAsync(TestCt);

        var stored = await ConnectionAsync(options);
        Assert.Equal(RegistrationStatus.Registered, stored.CallbackRegistration);
    }

    // An instance that turned the key down was reached but answered no list, so it says nothing
    // about the registration and the last answer stands.
    [Fact]
    public async Task ARejectedKeyLeavesTheRegistrationReadingAlone()
    {
        var options = await SeededAsync(
            "5.0.0.320", Verified, Verified, registration: RegistrationStatus.Registered);
        var notifications = Listing("[]");

        await NewRunner(StatusRecordingHandler.RejectingTheKey(), options, KeyPort(), notifications)
            .TestStoredAsync(TestCt);

        Assert.Empty(notifications.Bindings);
        var stored = await ConnectionAsync(options);
        Assert.Equal(RegistrationStatus.Registered, stored.CallbackRegistration);
    }

    // A reading that did not arrive settles nothing, and must not turn a connection the instance
    // answered into a failed test. An instance that took the request and answered nothing within the
    // bound is the same absence.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AReadingThatDidNotArriveLeavesTheStatusAndTheTestAloneAndEmitsOneLine(
        bool timedOut)
    {
        var options = await SeededAsync(
            null, null, null, registration: RegistrationStatus.Registered);
        var log = new CapturingLogger<ConnectionTestRunner>();

        var view = await NewRunner(
                StatusRecordingHandler.Reporting("5.0.0.320"),
                options,
                KeyPort(),
                ListingNothing(timedOut),
                log)
            .TestStoredAsync(TestCt);

        Assert.Equal(ConnectionFailureKind.Connected, view.Kind);
        var stored = await ConnectionAsync(options);
        Assert.Equal(RegistrationStatus.Registered, stored.CallbackRegistration);
        Assert.Equal("5.0.0.320", stored.RecordedVersion);

        // Counted, not merely present: a second line for one swallowed failure is the defect.
        Assert.Single(log.Entries);
    }

    // The control for the line above: a reading that arrived says nothing in the log.
    [Fact]
    public async Task AReadingThatArrivedEmitsNoLine()
    {
        var options = await SeededAsync(null, null, null);
        var log = new CapturingLogger<ConnectionTestRunner>();

        await NewRunner(
                StatusRecordingHandler.Reporting("5.0.0.320"),
                options,
                KeyPort(),
                Listing(Registered),
                log)
            .TestStoredAsync(TestCt);

        Assert.Empty(log.Entries);
    }

    // The competing writer here is a settings save that moved the address. The probe answered about
    // the instance the row named when it started, so none of the three readings describes the
    // instance the record now names.
    [Fact]
    public async Task AStoredTestWhoseAddressMovedUnderTheProbeRecordsNoneOfWhatItRead()
    {
        var options = await SeededAsync(null, null, null);
        var credentials = KeyPort();
        var instance = StatusRecordingHandler.Reporting(
            "5.0.0.320",
            _ =>
            {
                credentials.Holding(HeldAddress, StoredKey);
                return Task.CompletedTask;
            });

        var view = await NewRunner(instance, options, credentials).TestStoredAsync(TestCt);

        // The view reports the probe that was made; it is only the record that is withheld.
        Assert.Equal(ConnectionFailureKind.Connected, view.Kind);
        var stored = await ConnectionAsync(options);
        Assert.Null(stored.RecordedVersion);
        Assert.Null(stored.VersionVerifiedAtUtc);
        Assert.Null(stored.LastReachableAtUtc);
        Assert.Equal(RegistrationStatus.NotCheckedYet, stored.CallbackRegistration);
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
        ICredentialPort credentials,
        RecordingClientSource? notifications = null,
        ILogger<ConnectionTestRunner>? log = null)
        => new(
            instance.Tester(),
            options,
            new OptionsWriteGate(),
            credentials,
            new NotificationPort((notifications ?? Listing(Registered)).Bound, NullLogger<NotificationPort>.Instance),
            new FixedClock(Now),
            log ?? NullLogger<ConnectionTestRunner>.Instance);

    // An instance whose notification list answers the registration reading a stored test takes.
    private static RecordingClientSource Listing(string list)
        => new(new RecordingWhisparrClient().Answering(
            nameof(IWhisparrClient.ListNotificationsAsync), RecordingWhisparrClient.Json(200, list)));

    // The one failure a registration read may raise: no whole answer arrived.
    private static RecordingClientSource ListingNothing(bool timedOut)
    {
        var client = new RecordingWhisparrClient();
        (timedOut ? client.TimingOut : client.Unreachable)
            .Add(nameof(IWhisparrClient.ListNotificationsAsync));
        return new RecordingClientSource(client);
    }

    private static RecordingCredentialPort KeyPort()
        => new RecordingCredentialPort().Holding(StoredAddress, StoredKey);

    // A key the port answers with verbatim, including the blank spellings a stored row cannot hold but
    // a hand-edited one could. A null key is a row holding the address alone, because the two share
    // one row and an absent row would be a missing address instead.
    private static ICredentialPort WithRawKey(RecordingCredentialPort port, string? key)
        => key is null
            ? new RecordingCredentialPort().HoldingAddressOnly(StoredAddress)
            : new RawKeyPort(port, key);

    private static async Task<WhisparrSyncConnection> ConnectionAsync(OptionsStore options)
    {
        var connection = (await options.LoadAsync(TestCt)).Connection;
        Assert.NotNull(connection);
        return connection;
    }

    private static async Task<OptionsStore> SeededAsync(
        string? recordedVersion,
        DateTimeOffset? verifiedAt,
        DateTimeOffset? lastReachableAt,
        RegistrationStatus registration = RegistrationStatus.NotCheckedYet)
    {
        var options = new OptionsStore(new FakeStore());
        await options.SaveAsync(
            new WhisparrSyncOptions
            {
                Connection = new WhisparrSyncConnection
                {
                    RecordedVersion = recordedVersion,
                    VersionVerifiedAtUtc = verifiedAt,
                    LastReachableAtUtc = lastReachableAt,
                    CallbackRegistration = registration,
                },
            },
            TestCt);

        return options;
    }

    private sealed class RawKeyPort(ICredentialPort inner, string key) : ICredentialPort
    {
        public async Task<WhisparrStoredConnection?> ReadConnectionAsync(CancellationToken ct)
        {
            var held = await inner.ReadConnectionAsync(ct);
            return new WhisparrStoredConnection(held?.Address ?? "", key);
        }

        public Task ApplyAsync(
            CredentialWrite write, string address, DateTimeOffset nowUtc, CancellationToken ct)
            => inner.ApplyAsync(write, address, nowUtc, ct);
    }
}
