using System.Net;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Connection;

// What one connection test answers, and which of it is recorded. A reading is recorded only of the
// connection that is saved, because the page states it as that connection's.
public sealed class StoredConnectionTestTests
{
    private static readonly DateTimeOffset Reached = new(2026, 5, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ATestOfTheSavedConnectionRecordsTheVersionAndWhenWhisparrAnswered()
    {
        await using var host = await StartAsync();
        host.Whisparr.SystemStatus["version"] = "5.0.0.321";

        var view = await TestAsync(host);

        Assert.Equal((ConnectionFailureKind.Connected, "5.0.0.321"), (view.Kind, view.Version));
        Assert.Equal(("5.0.0.321", Now), await RecordedAsync(host));
        var sent = Assert.Single(host.Whisparr.Requests);
        Assert.Equal(WhisparrDouble.Address + "/api/v5/system/status", sent.Address.AbsoluteUri);
        Assert.Equal(WhisparrDouble.ApiKey, sent.ApiKey);
    }

    // The reader may only be considering what is typed in the form.
    [Fact]
    public async Task ATestOfAnotherAddressRecordsNothing()
    {
        await using var host = await StartAsync();
        host.Whisparr.Answering = sent => sent.Address.AbsolutePath == "/other/api/v5/system/status"
            ? WhisparrDouble.Json(HttpStatusCode.OK, """{"appName":"Whisparr","version":"5.9.9.9999"}""")
            : null;

        var view = await TestAsync(host, WhisparrDouble.Address + "/other", "another-key");

        Assert.Equal((ConnectionFailureKind.Connected, "5.9.9.9999"), (view.Kind, view.Version));
        Assert.Equal(("5.0.0.320", Reached), await RecordedAsync(host));
    }

    // It did reach the saved instance, with what may be another key.
    [Fact]
    public async Task ATestOfTheSavedAddressAsTypedRecordsOnlyThatWhisparrAnswered()
    {
        await using var host = await StartAsync();
        host.Whisparr.SystemStatus["version"] = "5.0.0.321";

        await TestAsync(host, "  HTTP://WHISPARR:6969/ ", WhisparrDouble.ApiKey);

        Assert.Equal(("5.0.0.320", Now), await RecordedAsync(host));
    }

    // Whisparr answers a wrong key with no content type, and an address that is not Whisparr's can
    // answer any path with a page.
    [Theory]
    [InlineData(401, null, "", ConnectionFailureKind.KeyRejected)]
    [InlineData(200, "text/html", "<html></html>", ConnectionFailureKind.NotTheWhisparrApi)]
    [InlineData(
        200, "application/json", """{"appName":"Whisparr","version":"3.3.8.1097"}""",
        ConnectionFailureKind.VersionNotManaged)]
    public async Task AnAnswerThatIsNoConnectionRecordsOnlyThatSomethingAnswered(
        int status, string? contentType, string body, ConnectionFailureKind kind)
    {
        await using var host = await StartAsync();
        host.Whisparr.Answering = _ =>
        {
            var answer = new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(body) };
            answer.Content.Headers.ContentType = contentType is null ? null : new(contentType);
            return answer;
        };

        Assert.Equal(kind, (await TestAsync(host)).Kind);

        Assert.Equal(("5.0.0.320", Now), await RecordedAsync(host));
    }

    [Fact]
    public async Task ATestThatReachesNothingRecordsNothing()
    {
        await using var host = await StartAsync();
        host.Whisparr.Unreachable = true;

        Assert.Equal(ConnectionFailureKind.Unreachable, (await TestAsync(host)).Kind);

        Assert.Equal(("5.0.0.320", Reached), await RecordedAsync(host));
    }

    // Clearing the key leaves the address saved beside a blank one.
    [Theory]
    [InlineData(null, null, ConnectionSetting.Address, null)]
    [InlineData("", WhisparrDouble.ApiKey, ConnectionSetting.Address, null)]
    [InlineData(WhisparrDouble.Address, "", ConnectionSetting.ApiKey, WhisparrDouble.Address + "/")]
    [InlineData(WhisparrDouble.Address, "   ", ConnectionSetting.ApiKey, WhisparrDouble.Address + "/")]
    public async Task ASavedConnectionThatIsNotWholeNamesWhatIsMissingAndSendsNothing(
        string? address, string? key, ConnectionSetting missing, string? shown)
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: address is not null);
        await using (var db = host.NewContext())
        {
            await db.Set<WhisparrCredentialEntity>().ExecuteUpdateAsync(
                row => row.SetProperty(saved => saved.Address, address).SetProperty(saved => saved.ApiKey, key),
                TestContext.Current.CancellationToken);
        }

        Assert.Equal(ConnectionTestView.NotConfigured(missing, shown), await TestAsync(host));

        Assert.Empty(host.Whisparr.Requests);
    }

    [Theory]
    [InlineData("file:///etc/passwd", WhisparrDouble.ApiKey, ConnectionSetting.Address)]
    [InlineData("ftp://whisparr:6969", WhisparrDouble.ApiKey, ConnectionSetting.Address)]
    [InlineData("whisparr:6969", WhisparrDouble.ApiKey, ConnectionSetting.Address)]
    [InlineData("not an address", WhisparrDouble.ApiKey, ConnectionSetting.Address)]
    [InlineData("", WhisparrDouble.ApiKey, ConnectionSetting.Address)]
    [InlineData(WhisparrDouble.Address, "", ConnectionSetting.ApiKey)]
    public async Task ATypedConnectionNoRequestCanBeSentToSendsNone(
        string address, string key, ConnectionSetting missing)
    {
        await using var host = await StartAsync();

        var view = await TestAsync(host, address, key);

        Assert.Equal((ConnectionFailureKind.NotConfigured, missing), (view.Kind, view.MissingSetting!.Value));
        Assert.Empty(host.Whisparr.Requests);
    }

    // Two addresses are the saved one in another spelling, and neither discards a reading.
    [Theory]
    [InlineData("http://whisparr:80", "http://whisparr/", true)]
    [InlineData("https://whisparr.example/base", "https://whisparr.example:443/base/", true)]
    [InlineData("http://whisparr", "https://whisparr", false)]
    [InlineData("http://whisparr:6969", "http://whisparr:6970", false)]
    [InlineData("http://whisparr:6969", "http://whisparr-other:6969", false)]
    public void AnotherSpellingOfOneAddressIsNotAChangeOfAddress(string stored, string typed, bool same)
        => Assert.Equal(same, ConnectionTester.IsSameAddress(stored, typed));

    // A delivery records its own reading on the same connection while the test waits for its answer.
    [Fact]
    public async Task WhatIsWrittenWhileTheTestWaitsIsKept()
    {
        await using var host = await StartAsync();
        await host.FinishSetupAsync();
        host.Whisparr.Arriving = async sent =>
        {
            if (sent.Is(HttpMethod.Get, "system/status"))
            {
                using var delivered = await host.DeliverAsync(new { eventType = "Test" });
                delivered.EnsureSuccessStatusCode();
            }
        };

        await TestAsync(host);

        Assert.Equal(("5.0.0.320", Now), await RecordedAsync(host));
        Assert.Equal(
            CallbackSecretPosition.OutOfBand,
            (await host.StoredOptionsAsync()).Connection!.LastCallbackSecretPosition);
    }

    // The answer is about the instance that was saved when the test began.
    [Fact]
    public async Task ATestWhoseAddressIsMovedWhileItWaitsRecordsNothing()
    {
        await using var host = await StartAsync();
        host.Whisparr.Arriving = _ => host.MoveConnectionAsync("http://whisparr-moved:6969");

        Assert.Equal(ConnectionFailureKind.Connected, (await TestAsync(host)).Kind);

        Assert.Equal(("5.0.0.320", Reached), await RecordedAsync(host));
    }

    // Whatever answers chooses these, and one of them is kept with the settings.
    [Fact]
    public async Task WhatTheAnswerNamesIsShortened()
    {
        await using var host = await StartAsync();
        host.Whisparr.SystemStatus["version"] = "5." + new string('0', 256);
        host.Whisparr.SystemStatus["branch"] = new string('b', 256);

        var view = await TestAsync(host);
        host.Whisparr.SystemStatus["appName"] = new string('a', 256);
        var other = await TestAsync(host);

        Assert.Equal((64, 64), (view.Version!.Length, view.Branch!.Length));
        Assert.Equal(64, other.OtherApplication!.Length);
        Assert.Equal(64, (await RecordedAsync(host)).Version!.Length);
    }

    [Theory]
    [InlineData("Radarr", "Radarr")]
    [InlineData("", null)]
    [InlineData("whisparr", null)]
    public async Task AnotherApplicationIsNamedAndOneWithNoNameIsNot(string appName, string? other)
    {
        await using var host = await StartAsync();
        host.Whisparr.SystemStatus["appName"] = appName;
        host.Whisparr.SystemStatus["version"] = "4.0";

        var view = await TestAsync(host);

        Assert.Equal((ConnectionFailureKind.VersionNotManaged, "4.0", other), (view.Kind, view.Version, view.OtherApplication));
    }

    // A saved connection that was reached before the case, on another day.
    private static async Task<WhisparrSyncHost> StartAsync()
    {
        var host = await WhisparrSyncHost.StartAsync(clock: new MovableClock(Now));
        await host.StoreOptionsAsync(new WhisparrSyncOptions
        {
            Connection = new WhisparrSyncConnection
            {
                BackstopWatermarkUtc = Now,
                RecordedVersion = "5.0.0.320",
                LastReachableAtUtc = Reached,
            },
        });
        return host;
    }

    private static Task<ConnectionTestView> TestAsync(
        WhisparrSyncHost host, string? address = null, string? apiKey = null)
        => host.PostAsync<ConnectionTestView>("connection/test", new { address, apiKey });

    private static async Task<(string? Version, DateTimeOffset? Reached)> RecordedAsync(WhisparrSyncHost host)
        => (await host.StoredOptionsAsync()).Connection is { } connection
            ? (connection.RecordedVersion, connection.LastReachableAtUtc)
            : (null, null);
}
