using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Connection;

// Whisparr holds one webhook of this extension, however often it is registered. An accepted write says
// only that the request was well formed, so what Whisparr lists afterwards is what is reported.
public sealed class RegistrationIdempotencyTests
{
    private const string Host = "http://cove:9999";

    private const string MovedHost = "https://media.example.com/cove";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // The body is made from the schema this Whisparr declares. The triggers it raises on its own are
    // left off, and the secret travels in a header, never in the address.
    [Fact]
    public async Task AFirstRegistrationReadsTheListAndCreatesTheWebhookTheSchemaDeclares()
    {
        await using var host = await WhisparrSyncHost.StartAsync();

        var view = await RegisterAsync(host, Host);

        Assert.Equal((RegistrationStatus.Registered, null), (view.Status, view.Refusal));
        Assert.Equal(
            [
                "GET notification/schema", "GET notification", "POST notification/test", "POST notification",
                "GET notification",
            ],
            host.Whisparr.Requests.Select(sent => sent.ToString())
                .Where(sent => sent.Contains(" notification", StringComparison.Ordinal)).TakeLast(5));
        var body = host.Whisparr.Writes.Single(sent => sent.Route == "notification").Json!.AsObject();
        Assert.Equal("Cove Whisparr Sync", body["name"]!.GetValue<string>());
        Assert.Equal(
            $$"""[{"name":"url","value":"{{Host + host.Route("callback")}}"},{"name":"method","value":1},"""
                + $$"""{"name":"headers","value":[{"key":"X-Cove-Whisparr-Sync-Secret","value":"{{view.Secret}}"}]}]""",
            body["fields"]!.ToJsonString());
        Assert.Equal(
            ["includeHealthWarnings", "onApplicationUpdate", "onHealthIssue", "onHealthRestored"],
            body.Where(member => member.Value is JsonValue value && value.TryGetValue<bool>(out var on) && !on)
                .Select(member => member.Key).Order(StringComparer.Ordinal));
        Assert.True(body["onDownload"]!.GetValue<bool>());
        Assert.DoesNotContain(body, member => member.Key.StartsWith("supports", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheNamesOfTheWebhookAreThoseTheSchemaGives()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var schema = JsonNode.Parse(
            ProbeFixtures.Read("whisparr-v5-5.0.0.320-notification-schema-webhook.json"))!;
        schema["implementationName"] = "An Echoed Name";
        schema["configContract"] = "AnEchoedContract";
        AnswerWith(host, HttpMethod.Get, "notification/schema", HttpStatusCode.OK, $"[{schema.ToJsonString()}]");

        await RegisterAsync(host, Host);

        var held = Assert.Single(host.Whisparr.Notifications);
        Assert.Equal(
            ("Webhook", "An Echoed Name", "AnEchoedContract"),
            (Text(held, "implementation"), Text(held, "implementationName"), Text(held, "configContract")));
    }

    // Whisparr takes a second webhook of the same name and address, and then sends every import twice.
    [Fact]
    public async Task TwoRegistrationsAtOnceLeaveOneWebhook()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        Task<CallbackView>? other = null;
        host.Whisparr.Arriving = async sent =>
        {
            if (other is null && sent.Is(HttpMethod.Post, "notification"))
            {
                other = RegisterAsync(host, Host);
                await Task.WhenAny(other, Task.Delay(TimeSpan.FromSeconds(1), Ct));
            }
        };

        await RegisterAsync(host, Host);
        await other!;

        Assert.Single(host.Whisparr.Notifications);
    }

    // An update replaces the whole entry, so what a person or Whisparr put in it is sent back with it.
    // The triggers an import arrives by are turned on again, and the others stay as they were.
    [Fact]
    public async Task ASecondRegistrationUpdatesTheEntryAndKeepsWhatElseItHolds()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await RegisterAsync(host, Host);
        var held = host.Whisparr.Notifications[0];
        held["tags"] = new JsonArray(3);
        held["onDownload"] = false;
        held["onUpgrade"] = false;
        held["onRename"] = false;
        held["fields"]![2]!["value"] = new JsonArray(
            new JsonObject { ["key"] = "X-Proxy-Key", ["value"] = "theirs" },
            new JsonObject { ["key"] = "X-Cove-Whisparr-Sync-Secret", ["value"] = "an-older-secret" });
        host.Whisparr.Forget();

        var view = await RegisterAsync(host, MovedHost);

        Assert.Equal((RegistrationStatus.Registered, null), (view.Status, view.Refusal));
        Assert.Equal(
            ["POST notification/test", $"PUT notification/{held["id"]}"],
            host.Whisparr.Writes.Select(sent => sent.ToString()));
        var updated = Assert.Single(host.Whisparr.Notifications);
        Assert.Equal(MovedHost + host.Route("callback"), UrlOf(updated));
        Assert.Equal("[3]", updated["tags"]!.ToJsonString());
        Assert.Equal(
            (true, true, false),
            (updated["onDownload"]!.GetValue<bool>(), updated["onUpgrade"]!.GetValue<bool>(),
                updated["onRename"]!.GetValue<bool>()));
        Assert.Equal(
            $$"""[{"key":"X-Cove-Whisparr-Sync-Secret","value":"{{view.Secret}}"},{"key":"X-Proxy-Key","value":"theirs"}]""",
            updated["fields"]![2]!["value"]!.ToJsonString());
    }

    // It has the name the person gave it, and the secret in its address. The entry before it calls
    // something else.
    [Fact]
    public async Task AWebhookAddedByHandIsFoundByItsAddressAndUpdated()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await RegisterAsync(host, Host);
        var byHand = host.Whisparr.Notifications[0];
        byHand["name"] = "Cove";
        byHand["fields"]![0]!["value"] = Host + host.Route("callback") + "?s=abc";
        var other = byHand.DeepClone().AsObject();
        other["id"] = 90;
        other["fields"]![0]!["value"] = "http://other:8080/hook";
        host.Whisparr.Notifications.Insert(0, other);

        Assert.Equal(RegistrationStatus.Registered, await CheckedStatusAsync(host));
        await RegisterAsync(host, Host);

        Assert.Equal(
            ["http://other:8080/hook", Host + host.Route("callback")],
            host.Whisparr.Notifications.Select(UrlOf));
    }

    // Created without the list, a second webhook would stand beside the one the answer did not show.
    [Theory]
    [InlineData("notification", HttpStatusCode.BadGateway, "<html><body>Bad Gateway</body></html>", RegistrationRefusalKind.NotSent)]
    [InlineData("notification/schema", HttpStatusCode.BadGateway, "<html><body>Bad Gateway</body></html>", RegistrationRefusalKind.NotSent)]
    [InlineData("notification/schema", HttpStatusCode.InternalServerError, "{}", RegistrationRefusalKind.NotSent)]
    [InlineData("notification/schema", HttpStatusCode.OK, """[{"implementation":"Discord"}]""", RegistrationRefusalKind.NoWebhookOffered)]
    public async Task ARegistrationThatHasNothingToStartFromCreatesNothing(
        string route, HttpStatusCode status, string answer, RegistrationRefusalKind kind)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        AnswerWith(host, HttpMethod.Get, route, status, answer);

        var view = await RegisterAsync(host, Host);

        Assert.Equal(new(kind, null, false), view.Refusal);
        Assert.NotEqual(RegistrationStatus.Registered, view.Status);
        Assert.Empty(host.Whisparr.Writes);
    }

    // Told that nothing is registered, a reader whose imports arrive would register again.
    [Theory]
    [InlineData(HttpStatusCode.NotFound, "")]
    [InlineData(HttpStatusCode.InternalServerError, "{}")]
    [InlineData(HttpStatusCode.OK, """{"message":"not a list"}""")]
    public async Task AnAnswerThatIsNoListLeavesTheStatusAsItWas(HttpStatusCode status, string answer)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await RegisterAsync(host, Host);
        AnswerWith(host, HttpMethod.Get, "notification", status, answer);

        Assert.Equal(RegistrationStatus.Registered, await CheckedStatusAsync(host));
    }

    // The entry Whisparr kept goes on delivering, so the status names it. In the first case it has the
    // very address that was sent, and an older secret.
    [Theory]
    [InlineData(Host, HttpStatusCode.ServiceUnavailable, "", RegistrationRefusalKind.Refused, null, true)]
    [InlineData(MovedHost, HttpStatusCode.Accepted, "{}", RegistrationRefusalKind.NotKept, null, false)]
    [InlineData(
        MovedHost, HttpStatusCode.InternalServerError, """{"message":"database is locked"}""",
        RegistrationRefusalKind.Refused, "database is locked", true)]
    [InlineData(MovedHost, null, "", RegistrationRefusalKind.NotFinished, null, false)]
    public async Task AnUpdateThatDidNotTakeKeepsTheStatusOfTheWebhookThatWhisparrKept(
        string address, HttpStatusCode? status, string answer, RegistrationRefusalKind kind, string? said, bool keeps)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await RegisterAsync(host, Host);
        var update = $"notification/{host.Whisparr.Notifications[0]["id"]}";
        HttpResponseMessage Answer()
            => status is { } code ? WhisparrDouble.Json(code, answer) : WhisparrDouble.Lost();
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Put, update) ? Answer() : null;

        var view = await RegisterAsync(host, address);

        Assert.Equal((RegistrationStatus.Registered, new(kind, said, keeps)), (view.Status, view.Refusal));
        Assert.Equal(RegistrationStatus.Registered, (await host.GetAsync<CallbackView>("callback/status")).Status);
        Assert.Equal(Host + host.Route("callback"), view.RegisteredAddress);
    }

    // Whisparr tests a webhook before it saves it, and names what went wrong in the message. The
    // secret is taken out of it. A proxy answers with a page of its own, which is logged once.
    [Theory]
    [InlineData(
        400,
        """[{"severity":"error","errorCode":"PredicateValidator","attemptedValue":"Cove Whisparr Sync","errorMessage":"Should be unique","propertyName":"Name"}]""",
        RegistrationRefusalKind.NameInUse, null, 0)]
    [InlineData(
        400, """[{"propertyName":"Url","errorCode":"PredicateValidator","errorMessage":"Invalid Url"}]""",
        RegistrationRefusalKind.Refused, "Invalid Url", 0)]
    [InlineData(
        500, """{"message":"Invalid URI: http://cove/callback?s=SECRET","description":"a stack trace"}""",
        RegistrationRefusalKind.Refused, "Invalid URI: http://cove/callback?s=(secret)", 0)]
    [InlineData(
        502, "<html><body>Bad Gateway</body></html>", RegistrationRefusalKind.Refused, null, 1)]
    public async Task ACreateWhisparrRefusedNamesWhy(
        int status, string answer, RegistrationRefusalKind kind, string? said, int unreadable)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var secret = (await host.GetAsync<CallbackView>("callback/status")).Secret;
        AnswerWith(
            host, HttpMethod.Post, "notification", (HttpStatusCode)status,
            answer.Replace("SECRET", secret, StringComparison.Ordinal));

        var view = await RegisterAsync(host, Host);

        Assert.Equal((RegistrationStatus.NotRegistered, new(kind, said, false)), (view.Status, view.Refusal));
        Assert.Equal(
            unreadable,
            host.Log.Lines.Count(line => line.Message.Contains("not JSON", StringComparison.Ordinal)));
    }

    // The reason is shown on the page and written in the log, and a reader copies both.
    [Fact]
    public async Task AnAddressWhisparrDidNotReachIsNamedWithoutTheSecret()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var secret = (await host.GetAsync<CallbackView>("callback/status")).Secret;
        AnswerWith(
            host, HttpMethod.Post, "notification/test", HttpStatusCode.BadRequest,
            $$"""[{"errorMessage":"Unable to send test message: Invalid URI: http://cove/callback?s={{secret}}"}]""");

        var view = await RegisterAsync(host, Host);

        Assert.Equal("Invalid URI: http://cove/callback?s=(secret)", Assert.Single(view.Unreached).Reason);
        Assert.DoesNotContain(host.Log.Lines, line => line.Message.Contains(secret, StringComparison.Ordinal));
    }

    private static Task<CallbackView> RegisterAsync(WhisparrSyncHost host, string address)
        => host.PostAsync<CallbackView>(
            "callback/register", new { callbackAddress = address + host.Route("callback") });

    // The status the setup check records from what Whisparr lists.
    private static async Task<RegistrationStatus> CheckedStatusAsync(WhisparrSyncHost host)
    {
        (await host.Http.PostAsync(host.Route("setup/check"), null, Ct)).EnsureSuccessStatusCode();
        return (await host.GetAsync<CallbackView>("callback/status")).Status;
    }

    private static void AnswerWith(
        WhisparrSyncHost host, HttpMethod method, string route, HttpStatusCode status, string answer)
        => host.Whisparr.Answering = sent => sent.Is(method, route) ? WhisparrDouble.Json(status, answer) : null;

    private static string Text(JsonObject row, string name) => row[name]!.GetValue<string>();

    private static string UrlOf(JsonObject row) => row["fields"]![0]!["value"]!.GetValue<string>();
}
