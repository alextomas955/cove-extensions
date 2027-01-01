using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WhisparrSync.Callback;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Callback;

// Whisparr tests an address before it is registered. The failures below are what its test answered
// in a container.
public sealed class CallbackRegistrationTests
{
    private const string Browser = "http://localhost:5073";

    private const string FirstOfMachine = "http://10.0.0.5:5073";

    private const string SecondOfMachine = "http://172.18.0.9:5073";

    private const string ThirdOfMachine = "http://192.168.1.20:5073";

    private const string Refused =
        """{"message":"Connection refused (localhost:5073)","description":"System.Net.Http.HttpRequestException"}""";

    private const string Unreachable =
        """{"message":"Host is unreachable (172.18.0.9:5073)","description":"System.Net.Http.HttpRequestException"}""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task WithNoAddressEnteredTheFirstInOrderThatWhisparrReachedIsRegisteredAndStored()
    {
        await using var host = await StartAsync();
        AnswerTests(host, address => address switch
        {
            Browser => (500, Refused),
            FirstOfMachine => null,
            _ => (200, "null"),
        });

        var view = await RegisterAsync(host, entered: null);

        Assert.Equal([FirstOfMachine, SecondOfMachine, ThirdOfMachine, Browser], Tested(host).Order());
        Assert.Equal((RegistrationStatus.Registered, SecondOfMachine), (view.Status, view.CoveAddress));
        Assert.Empty(view.Unreached);
        Assert.Equal(SecondOfMachine, await StoredHostAsync(host));
        Assert.Equal(SecondOfMachine, HeldBy(host));
    }

    [Fact]
    public async Task WhereWhisparrReachedNoneNothingIsRegisteredAndEachIsNamedWithWhatStoppedIt()
    {
        await using var host = await StartAsync();
        var refusal = $"HTTP request failed: [401:Unauthorized] [POST] at [{ThirdOfMachine + host.Route("callback")}]";
        AnswerTests(host, address => address switch
        {
            Browser => (500, Refused),
            FirstOfMachine => null,
            SecondOfMachine => (500, Unreachable),
            _ => (400, $$"""
                [{"isWarning":false,"propertyName":"Url","errorMessage":"Unable to send test message: Unable to post to webhook: {{refusal}}","severity":"error"}]
                """),
        });

        var view = await RegisterAsync(host, entered: null);

        Assert.Equal(
            [
                new(Browser, "the connection was refused"),
                new(FirstOfMachine, "no answer"),
                new(SecondOfMachine, "no answer"),
                new(ThirdOfMachine, refusal),
            ],
            view.Unreached);
        Assert.All(host.Whisparr.Writes, sent => Assert.Equal("notification/test", sent.Route));
        Assert.Equal("", await StoredHostAsync(host));
    }

    // A login proxy, or one that sends http to https, redirects the call. Whisparr follows that with a GET,
    // and a page answers it.
    [Fact]
    public async Task AnAddressWhereSomethingElseAnswersWhisparrIsNotReached()
    {
        await using var host = await StartAsync();
        var reachesCove = host.Whisparr.Calling;
        host.Whisparr.Calling = call => call.RequestUri!.Authority == new Uri(Browser).Authority
            ? Task.FromResult(WhisparrDouble.Json(HttpStatusCode.OK, "<html>Sign in</html>"))
            : reachesCove(call);

        var found = await RegisterAsync(host, entered: null);
        var entered = await RegisterAsync(host, Browser);

        Assert.Equal((RegistrationStatus.Registered, FirstOfMachine), (found.Status, found.CoveAddress));
        Assert.Equal([new(Browser, "something other than Cove answered")], entered.Unreached);
        Assert.Equal(FirstOfMachine, HeldBy(host));
        Assert.Equal(FirstOfMachine, await StoredHostAsync(host));
    }

    // A name and a password in front of the host are no part of the address.
    [Fact]
    public async Task AnEnteredAddressIsTheOnlyOneTestedAndIsKeptWithoutItsCredentials()
    {
        await using var host = await StartAsync();

        var view = await RegisterAsync(host, "http://someone:hunter2@192.168.1.20:5073");

        Assert.Equal([ThirdOfMachine], Tested(host));
        Assert.Equal((RegistrationStatus.Registered, ThirdOfMachine), (view.Status, HeldBy(host)));
        Assert.Equal(ThirdOfMachine, await StoredHostAsync(host));
    }

    // Testing the addresses Cove finds instead would answer about addresses the user did not type.
    [Fact]
    public async Task AnEnteredAddressThatIsNoUrlIsNamedAndNothingIsTested()
    {
        await using var host = await StartAsync();

        var view = await RegisterAsync(host, " 192.168.1.20:5073 ");

        Assert.Equal(
            [new("192.168.1.20:5073", "not a full address with http:// or https:// at the start")],
            view.Unreached);
        Assert.Empty(host.Whisparr.Writes);
        Assert.Equal("", await StoredHostAsync(host));
    }

    [Fact]
    public async Task AnAddressFoundTwiceIsTestedOnce()
    {
        await using var host = await StartAsync();

        await RegisterAsync(host, entered: null, browser: ThirdOfMachine);

        Assert.Single(Tested(host), ThirdOfMachine);
    }

    // Kept after Whisparr could not reach it, the page would name an address Whisparr does not deliver to.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnotherAddressReplacesTheRegisteredOneOnlyWhereWhisparrReachedIt(bool reached)
    {
        await using var host = await StartAsync();
        await RegisterAsync(host, SecondOfMachine);
        AnswerTests(host, _ => reached
            ? (200, "null")
            : (500, """{"message":"Name or service not known (192.168.1.20:5073)"}"""));

        var view = await RegisterAsync(host, ThirdOfMachine);

        var kept = reached ? ThirdOfMachine : SecondOfMachine;
        Assert.Equal(kept, await StoredHostAsync(host));
        Assert.Equal(kept, HeldBy(host));
        Assert.Equal(kept + host.Route("callback"), view.RegisteredAddress);
        Assert.Equal(
            reached
                ? []
                : [new UnreachedAddress(ThirdOfMachine, "Name or service not known (192.168.1.20:5073)")],
            view.Unreached);
    }

    // A user who adds the webhook by hand in Whisparr copies the header off the page.
    [Fact]
    public async Task ThePageOffersTheHeaderThatARegistrationSends()
    {
        await using var host = await StartAsync();

        await RegisterAsync(host, ThirdOfMachine);
        var view = await host.GetAsync<CallbackView>("callback/status");

        var header = Assert.Single(FieldOf(host.Whisparr.Notifications.Single(), "headers").AsArray())!;
        Assert.Equal(
            (header["key"]!.GetValue<string>(), header["value"]!.GetValue<string>()),
            (view.SecretHeader, view.Secret));
        Assert.Equal(FieldOf(host.Whisparr.Notifications.Single(), "url").GetValue<string>(), view.RegisteredAddress);
    }

    [Theory]
    [InlineData("", WhisparrDouble.ApiKey)]
    [InlineData(WhisparrDouble.Address, "")]
    public async Task AConnectionThatIsNotWholeIsSentNothing(string address, string apiKey)
    {
        await using var host = await StartAsync();
        await host.PutAsync<WhisparrSyncSettingsSaveResult>(
            "settings",
            new WhisparrSyncSettingsSaveRequest(new(
                address, apiKey.Length > 0 ? KeyWriteSignal.Replace : KeyWriteSignal.Clear, apiKey)));
        host.Whisparr.Forget();

        using var answered = await PostAsync(host, ThirdOfMachine, Browser);

        Assert.Equal(HttpStatusCode.Conflict, answered.StatusCode);
        Assert.Empty(host.Whisparr.Requests);
    }

    // The setup check before it reads the list, and never the schema.
    [Theory]
    [InlineData("notification/schema", RegistrationStatus.NotRegistered)]
    [InlineData("notification", RegistrationStatus.NotCheckedYet)]
    public async Task ALostConnectionBeforeTheTestsIsRefusedAndNothingIsRegistered(
        string route, RegistrationStatus status)
    {
        await using var host = await StartAsync();
        host.Whisparr.LosesTheConnectionOn(HttpMethod.Get, route);

        var view = await RegisterAsync(host, ThirdOfMachine);

        Assert.Equal(new(RegistrationRefusalKind.NotSent, null, false), view.Refusal);
        Assert.Equal(status, view.Status);
        Assert.Empty(host.Whisparr.Writes);
        Assert.Equal("", await StoredHostAsync(host));
    }

    // The key can be cleared between the setup check of the route and the registration. An answer
    // without a refusal reads as a webhook that Whisparr has.
    [Fact]
    public async Task ARegistrationThatFindsNoConnectionSaysThatNothingWasSent()
    {
        await using var host = await StartAsync();
        await RegisterAsync(host, ThirdOfMachine);
        await host.GetAsync<SetupCheckView>("setup");
        await using (var db = host.NewContext())
        {
            await db.Set<WhisparrCredentialEntity>().ExecuteUpdateAsync(
                row => row.SetProperty(stored => stored.ApiKey, ""), Ct);
        }

        host.Whisparr.Forget();
        var view = await RegisterAsync(host, FirstOfMachine);

        Assert.Equal(new(RegistrationRefusalKind.NotSent, null, false), view.Refusal);
        Assert.Empty(host.Whisparr.Requests);
    }

    [Fact]
    public async Task ATestWhoseConnectionIsLostNamesTheAddressWithNoAnswer()
    {
        await using var host = await StartAsync();
        host.Whisparr.LosesTheConnectionOn(HttpMethod.Post, "notification/test");

        var view = await RegisterAsync(host, ThirdOfMachine);

        Assert.Equal([new(ThirdOfMachine, "no answer")], view.Unreached);
        Assert.Empty(host.Whisparr.Notifications);
    }

    [Fact]
    public async Task ATestThatWhisparrRefusedWithoutATextSaysSo()
    {
        await using var host = await StartAsync();
        AnswerTests(host, _ => (500, ""));

        var view = await RegisterAsync(host, ThirdOfMachine);

        Assert.Equal([new(ThirdOfMachine, "Whisparr gave no reason")], view.Unreached);
    }

    // The write can have been taken before the connection was lost, so the list is read again and the
    // status says what it holds.
    [Theory]
    [InlineData(false, RegistrationStatus.NotRegistered)]
    [InlineData(true, RegistrationStatus.Registered)]
    public async Task AWriteWhoseConnectionIsLostIsNotFinishedAndTheStatusIsWhatTheListHolds(
        bool taken, RegistrationStatus status)
    {
        await using var host = await StartAsync();
        Func<SentRequest, HttpResponseMessage?> lose =
            sent => sent.Is(HttpMethod.Post, "notification") ? WhisparrDouble.Lost() : null;
        if (taken)
        {
            host.Whisparr.AnsweringAfter = lose;
        }
        else
        {
            host.Whisparr.Answering = lose;
        }

        var view = await RegisterAsync(host, ThirdOfMachine);

        Assert.Equal((status, new(RegistrationRefusalKind.NotFinished, null, false)), (view.Status, view.Refusal));
        Assert.Equal(taken ? 1 : 0, host.Whisparr.Notifications.Count);
        Assert.Equal("", await StoredHostAsync(host));
    }

    [Fact]
    public async Task AnAcceptedWriteWhoseListIsNotReadAfterItIsNotConfirmed()
    {
        await using var host = await StartAsync();
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "notification")
            && host.Whisparr.Writes.Any(write => write.Route == "notification")
                ? WhisparrDouble.Lost()
                : null;

        var view = await RegisterAsync(host, ThirdOfMachine);

        Assert.Equal(new(RegistrationRefusalKind.NotConfirmed, null, false), view.Refusal);
        Assert.Equal(RegistrationStatus.NotRegistered, view.Status);
    }

    // The reason is known, whether or not the list can be read after it. What the list holds is not.
    [Theory]
    [InlineData("""{"message":"database is locked"}""", "database is locked")]
    [InlineData("", null)]
    public async Task ARefusedWriteKeepsItsReasonWhereTheListIsNotReadAfterIt(string answer, string? said)
    {
        await using var host = await StartAsync();
        host.Whisparr.Answering = sent => sent.ToString() switch
        {
            "POST notification" => WhisparrDouble.Json(HttpStatusCode.InternalServerError, answer),
            "GET notification" when host.Whisparr.Writes.Any(write => write.Route == "notification")
                => WhisparrDouble.Lost(),
            _ => null,
        };

        var view = await RegisterAsync(host, ThirdOfMachine);

        Assert.Equal(new(RegistrationRefusalKind.Refused, said, false), view.Refusal);
        Assert.Equal(RegistrationStatus.NotRegistered, view.Status);
        Assert.Single(host.Log.Lines, line => line.Message.Contains("answered 500 and", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhereTheListIsNotReadTheStatusOfTheLastCheckStays(bool written)
    {
        await using var host = await StartAsync();
        await RegisterAsync(host, ThirdOfMachine);
        host.Whisparr.Forget();
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "notification")
            && (!written || host.Whisparr.Writes.Any(write => write.Route.StartsWith("notification/", StringComparison.Ordinal)))
                ? WhisparrDouble.Lost()
                : null;

        Assert.NotNull((await RegisterAsync(host, ThirdOfMachine)).Refusal);

        Assert.Equal(
            RegistrationStatus.Registered, (await host.GetAsync<CallbackView>("callback/status")).Status);
    }

    // A save that moves the connection while Whisparr is asked leaves an answer about another Whisparr.
    // What the setup check found before it stays.
    [Theory]
    [InlineData(false, RegistrationStatus.Registered)]
    [InlineData(true, RegistrationStatus.NotRegistered)]
    public async Task TheAnswerIsStoredOnlyForTheWhisparrThatGaveIt(bool moved, RegistrationStatus stored)
    {
        await using var host = await StartAsync();
        host.Whisparr.Arriving = async sent =>
        {
            if (moved && sent.Is(HttpMethod.Post, "notification"))
            {
                await host.MoveConnectionAsync("http://whisparr-elsewhere:6969");
            }
        };

        await RegisterAsync(host, ThirdOfMachine);

        Assert.Single(host.Whisparr.Notifications);
        Assert.Equal(stored, (await host.GetAsync<CallbackView>("callback/status")).Status);
    }

    // Whisparr can deliver while a registration waits for its answer. This webhook was added by hand,
    // with the secret in its address.
    [Fact]
    public async Task ADeliveryThatArrivesDuringARegistrationIsKept()
    {
        await using var host = await StartAsync();
        var secret = (await host.GetAsync<CallbackView>("callback/status")).Secret;
        host.Whisparr.Arriving = async sent =>
        {
            if (sent.Is(HttpMethod.Post, "notification"))
            {
                (await host.Http.PostAsJsonAsync(host.Route("callback?s=" + secret), new { eventType = "Test" }, Ct))
                    .EnsureSuccessStatusCode();
            }
        };

        var answered = await RegisterAsync(host, ThirdOfMachine);
        var stored = await host.GetAsync<CallbackView>("callback/status");

        Assert.All(
            [answered, stored],
            view => Assert.Equal(
                (RegistrationStatus.Registered, CallbackSecretPosition.Address),
                (view.Status, view.LastEventSecretPosition)));
    }

    // Whether Cove turns sign-in on after a call depends on things this extension cannot read, so the
    // risk is reported and the registration goes ahead.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARegistrationGoesAheadAndSaysWhetherCoveMightTurnSignInOn(bool signInOn)
    {
        await using var host = await StartAsync();
        host.Configuration.Auth.Enabled = signInOn;

        var view = await RegisterAsync(host, ThirdOfMachine);

        Assert.Equal((RegistrationStatus.Registered, signInOn), (view.Status, view.RegistrationIsSafe));
        Assert.Equal(signInOn, (await host.GetAsync<CallbackView>("callback/status")).RegistrationIsSafe);
    }

    // Cove reads no forwarded headers itself, so behind a proxy a request names the proxy's hop to Cove.
    [Theory]
    [InlineData(null, null, Browser)]
    [InlineData("https", "cove.example.test", "https://cove.example.test")]
    [InlineData("https, http", "cove.example.test:8443, cove-internal:5073", "https://cove.example.test:8443")]
    [InlineData(null, "cove.example.test:8080", "http://cove.example.test:8080")]
    [InlineData("ftp", "cove.example.test/elsewhere?x=1", Browser)]
    public async Task TheOfferedAddressIsTheOneTheProxyForwarded(string? scheme, string? forwarded, string expected)
    {
        await using var host = await StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, Browser + host.Route("callback/status"));
        request.Headers.Add("X-Forwarded-Proto", scheme is null ? [] : [scheme]);
        request.Headers.Add("X-Forwarded-Host", forwarded is null ? [] : [forwarded]);

        using var answered = await host.Http.SendAsync(request, Ct);

        var view = (await answered.Content.ReadFromJsonAsync<CallbackView>(Ct))!;
        Assert.Equal(expected + host.Route("callback"), view.RegisteredAddress);
    }

    // Loopback, public, IPv6 and 172.32.0.0 are not offered. The rest are, in this order.
    private static async Task<WhisparrSyncHost> StartAsync()
    {
        var host = await WhisparrSyncHost.StartAsync(alsoReplacing: services => services.Replace(
            ServiceDescriptor.Singleton<MachineAddressSource>(() =>
            [
                IPAddress.Parse("127.0.0.1"),
                IPAddress.Parse("10.0.0.5"),
                IPAddress.Parse("8.8.8.8"),
                IPAddress.Parse("172.32.0.1"),
                IPAddress.Parse("172.18.0.9"),
                IPAddress.Parse("fe80::1"),
                IPAddress.Parse("192.168.1.20"),
            ])));
        host.LocalPort = 5073;
        return host;
    }

    private static async Task<CallbackView> RegisterAsync(
        WhisparrSyncHost host, string? entered, string browser = Browser)
    {
        using var answered = await PostAsync(host, entered, browser);
        answered.EnsureSuccessStatusCode();
        return (await answered.Content.ReadFromJsonAsync<CallbackView>(Ct))!;
    }

    private static Task<HttpResponseMessage> PostAsync(WhisparrSyncHost host, string? entered, string browser)
        => host.Http.PostAsJsonAsync(
            browser + host.Route("callback/register"), new RegisterCallbackRequest(entered), Ct);

    // What Whisparr's test of each address answers. Null is an address it waited for too long, and 200 is one
    // where its call reached Cove. Whisparr names an address as it called it.
    private static void AnswerTests(WhisparrSyncHost host, Func<string, (int Status, string Body)?> answer)
        => host.Whisparr.Answering = sent =>
        {
            if (!sent.Is(HttpMethod.Post, "notification/test"))
            {
                return null;
            }

            var (status, body) = answer(TestedBy(host, sent))
                ?? throw new TaskCanceledException("The request timed out.");
            var called = FieldOf(sent.Json!, "url").GetValue<string>();
            return status == 200
                ? null
                : WhisparrDouble.Json(
                    (HttpStatusCode)status, body.Replace(called.Split('?')[0], called, StringComparison.Ordinal));
        };

    private static List<string> Tested(WhisparrSyncHost host)
        => [.. host.Whisparr.Writes
            .Where(sent => sent.Route == "notification/test")
            .Select(sent => TestedBy(host, sent))];

    // A test names itself in the query of the address, which is no part of what is registered.
    private static string TestedBy(WhisparrSyncHost host, SentRequest test)
        => CoveIn(host, test.Json!).Split('?')[0];

    private static async Task<string> StoredHostAsync(WhisparrSyncHost host)
        => (await host.StoredOptionsAsync()).CallbackHost;

    private static string HeldBy(WhisparrSyncHost host) => CoveIn(host, host.Whisparr.Notifications.Single());

    // The part of a webhook's address before this extension's route.
    private static string CoveIn(WhisparrSyncHost host, JsonNode webhook)
        => FieldOf(webhook, "url").GetValue<string>().Replace(host.Route("callback"), "", StringComparison.Ordinal);

    private static JsonNode FieldOf(JsonNode webhook, string name)
        => webhook["fields"]!.AsArray().Single(field => field!["name"]!.GetValue<string>() == name)!["value"]!;
}
