using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

// The arguments are asserted rather than the call counts, because an update against the found
// identifier and a second create are both one call. An acceptance status says only that a request
// was well formed, so success is reported where a re-read of the list found the address sent.
public sealed class RegistrationIdempotencyTests
{
    private static readonly Uri Instance = new("http://whisparr:6969/");
    private const string ApiKey = "7c7c7c7c7c7c7c7c7c7c7c7c7c7c7c7c";
    private const string Secret = "not-a-real-secret";
    private const string Address = "http://cove:5073/api/extensions/com.alextomas955.whisparrsync/callback";
    private const string Route = "/api/extensions/com.alextomas955.whisparrsync/callback";
    private const string MovedAddress =
        "https://media.example.com/cove/api/extensions/com.alextomas955.whisparrsync/callback";

    private const string Schema =
        """
        [{"implementation":"Webhook","implementationName":"Webhook","configContract":"WebhookSettings",
          "onDownload":false,"onRename":false,"onHealthIssue":false,"supportsOnDownload":true,
          "fields":[{"name":"url"},{"name":"method"},{"name":"headers"}]}]
        """;

    private static string ListHolding(string url, string extra = "")
        => $$"""
        [{"id":7,"name":"Cove Whisparr Sync","onDownload":true,"tags":[],{{extra}}
          "fields":[{"name":"url","value":"{{url}}"},{"name":"method","value":1}]}]
        """;

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AFirstRegistrationReadsTheListAndThenCreates()
    {
        var client = ClientAnswering(listBefore: "[]", listAfter: ListHolding(Address));

        var outcome = await PortOver(client)
            .RegisterAsync(Bound(client), [Address], Secret, TestCt);

        Assert.Equal(RegistrationStatus.Registered, outcome.Status);
        Assert.True(outcome.Created);
        Assert.Null(outcome.Refusal);
        Assert.Equal(Address, outcome.StoredAddress);

        Assert.Equal(
            [
                nameof(IWhisparrClient.ReadNotificationSchemaAsync),
                nameof(IWhisparrClient.ListNotificationsAsync),
                nameof(IWhisparrClient.TestNotificationAsync),
                nameof(IWhisparrClient.CreateNotificationAsync),
                nameof(IWhisparrClient.ListNotificationsAsync),
            ],
            client.IdAndBodyCalls.Select(call => call.Verb));
    }

    [Fact]
    public async Task ASecondRegistrationUpdatesTheFoundEntryRatherThanCreatingASecond()
    {
        var client = ClientAnswering(
            listBefore: ListHolding(Address), listAfter: ListHolding(MovedAddress));

        var outcome = await PortOver(client)
            .RegisterAsync(Bound(client), [MovedAddress], Secret, TestCt);

        Assert.Equal(RegistrationStatus.Registered, outcome.Status);
        Assert.False(outcome.Created);
        Assert.Equal(MovedAddress, outcome.StoredAddress);

        Assert.DoesNotContain(
            nameof(IWhisparrClient.CreateNotificationAsync),
            client.IdAndBodyCalls.Select(call => call.Verb));

        var update = Assert.Single(
            client.IdAndBodyCalls, call => call.Verb == nameof(IWhisparrClient.UpdateNotificationAsync));
        Assert.Equal(7, update.Id);
        Assert.Equal(Instance, update.BaseAddress);
        Assert.Equal(MovedAddress, UrlFieldOf(update.Body!));

        // The instance enforces uniqueness itself, so this code does not reimplement the check: the
        // list is read to find and to read back, and for nothing else.
        Assert.Equal(
            2,
            client.IdAndBodyCalls.Count(call => call.Verb == nameof(IWhisparrClient.ListNotificationsAsync)));
    }

    // The update spreads the listed entry. An update is a replacement, so a fresh body would
    // silently drop a member the connected build carries and this code does not know about.
    [Fact]
    public async Task TheUpdateKeepsMembersOfTheListedEntryThisCodeDoesNotKnowAbout()
    {
        var client = ClientAnswering(
            listBefore: ListHolding(Address, "\"aFieldThisBuildCarries\":\"keep-me\","),
            listAfter: ListHolding(MovedAddress));

        await PortOver(client)
            .RegisterAsync(Bound(client), [MovedAddress], Secret, TestCt);

        var update = client.IdAndBodyCalls
            .Single(call => call.Verb == nameof(IWhisparrClient.UpdateNotificationAsync))
            .Body!;

        Assert.Equal("keep-me", update["aFieldThisBuildCarries"]!.GetValue<string>());
        Assert.Equal(7, update["id"]!.GetValue<int>());
        Assert.Equal(MovedAddress, UrlFieldOf(update));
    }

    // A person switched the webhook's triggers off in Whisparr, or added a header their proxy wants.
    // Registering again has to bring the imports back without taking the header away.
    [Fact]
    public async Task AnUpdateTurnsTheImportTriggersOnAndKeepsThePersonsOwnHeaders()
    {
        var client = ClientAnswering(
            listBefore: $$"""
                [{"id":7,"name":"Cove Whisparr Sync","onDownload":false,"onUpgrade":false,"onRename":false,
                  "fields":[{"name":"url","value":"{{Address}}"},{"name":"method","value":1},
                   {"name":"headers","value":[{"key":"X-Proxy-Key","value":"theirs"},
                    {"key":"X-Cove-Whisparr-Sync-Secret","value":"an-older-secret"}]}]}]
                """,
            listAfter: ListHolding(Address));

        await PortOver(client).RegisterAsync(Bound(client), [Address], Secret, TestCt);

        var update = client.IdAndBodyCalls
            .Single(call => call.Verb == nameof(IWhisparrClient.UpdateNotificationAsync))
            .Body!;
        Assert.True(update["onDownload"]!.GetValue<bool>());
        Assert.True(update["onUpgrade"]!.GetValue<bool>());
        Assert.False(update["onRename"]!.GetValue<bool>());
        var headers = ((JsonArray)update["fields"]!)
            .Single(field => field!["name"]!.GetValue<string>() == "headers")!["value"]!;
        Assert.Equal(
            [("X-Cove-Whisparr-Sync-Secret", Secret), ("X-Proxy-Key", "theirs")],
            ((JsonArray)headers).Select(
                header => (header!["key"]!.GetValue<string>(), header["value"]!.GetValue<string>())));
    }

    // Creating on this answer would leave a second webhook beside one the list did not show.
    [Fact]
    public async Task AListThatCouldNotBeReadCreatesNothing()
    {
        var client = ClientAnswering(listBefore: "[]", listAfter: "[]");
        client.Answering(
            nameof(IWhisparrClient.ListNotificationsAsync),
            RecordingWhisparrClient.Json(502, "<html><body>Bad Gateway</body></html>"));

        var outcome = await PortOver(client).RegisterAsync(Bound(client), [Address], Secret, TestCt);

        Assert.Equal("the instance did not return its list of connections", outcome.Refusal);
        Assert.Equal(RegistrationStatus.NotCheckedYet, outcome.Status);
        Assert.DoesNotContain(
            nameof(IWhisparrClient.CreateNotificationAsync),
            client.IdAndBodyCalls.Select(call => call.Verb));
    }

    // The earlier entry holds the same address, so the read-back alone reads as a success while
    // Whisparr goes on sending the earlier secret.
    [Fact]
    public async Task ARefusedUpdateOfTheSameAddressIsNotReportedAsRegistered()
    {
        var client = ClientAnswering(listBefore: ListHolding(Address), listAfter: ListHolding(Address));
        client.Answering(
            nameof(IWhisparrClient.UpdateNotificationAsync), RecordingWhisparrClient.Json(503, ""));

        var outcome = await PortOver(client).RegisterAsync(Bound(client), [Address], Secret, TestCt);

        Assert.Equal(RegistrationStatus.NotRegistered, outcome.Status);
        Assert.Equal(
            "the write answered 503 and the instance kept the connection it already had",
            outcome.Refusal);
    }

    // The case the read-back exists for: the write answers 202 and the notification still points
    // somewhere else.
    [Fact]
    public async Task AnAcceptedWriteWhoseEffectTheListDoesNotShowIsNotReportedAsRegistered()
    {
        var client = ClientAnswering(
            listBefore: ListHolding(Address), listAfter: ListHolding(Address));
        client.Answering(
            nameof(IWhisparrClient.UpdateNotificationAsync), RecordingWhisparrClient.Json(202, "{}"));

        var outcome = await PortOver(client)
            .RegisterAsync(Bound(client), [MovedAddress], Secret, TestCt);

        Assert.Equal(RegistrationStatus.NotRegistered, outcome.Status);
        Assert.NotNull(outcome.Refusal);
        Assert.Contains(Address, outcome.Refusal, StringComparison.Ordinal);
        Assert.Equal(Address, outcome.StoredAddress);
    }

    // The refusal entry here is given a key set and ordering of its own, so a branch on the entry's
    // shape would miss it.
    [Fact]
    public async Task ADuplicateNameRefusalIsReadOffThePropertyAndErrorCode()
    {
        var client = ClientAnswering(listBefore: "[]", listAfter: "[]");
        client.Answering(
            nameof(IWhisparrClient.CreateNotificationAsync),
            RecordingWhisparrClient.Json(
                400,
                """
                [{"formattedMessageArguments":[],"severity":"error","errorCode":"PredicateValidator",
                  "attemptedValue":"Cove Whisparr Sync","errorMessage":"Should be unique",
                  "propertyName":"Name"}]
                """));

        var outcome = await PortOver(client)
            .RegisterAsync(Bound(client), [Address], Secret, TestCt);

        Assert.Equal(RegistrationStatus.NotRegistered, outcome.Status);
        Assert.Equal(
            "the instance already holds a differently-addressed connection under this name",
            outcome.Refusal);
    }

    // v5 tests a webhook before it saves it, and answers a test that cannot reach the address with a
    // 500 whose message names the failure. The message is shown with the secret taken out.
    [Theory]
    [InlineData(
        "Connection refused (localhost:5073)",
        "the write answered 500: Connection refused (localhost:5073)")]
    [InlineData(
        "Invalid URI: http://cove/callback?s=not-a-real-secret",
        "the write answered 500: Invalid URI: http://cove/callback?s=(secret)")]
    public async Task AFailedWriteNamesTheMessageTheInstanceAnsweredWith(string message, string refusal)
    {
        var client = ClientAnswering(listBefore: "[]", listAfter: "[]");
        client.Answering(
            nameof(IWhisparrClient.CreateNotificationAsync),
            RecordingWhisparrClient.Json(
                500,
                new JsonObject { ["message"] = message, ["description"] = "a stack trace" }
                    .ToJsonString()));

        var outcome = await PortOver(client)
            .RegisterAsync(Bound(client), [Address], Secret, TestCt);

        Assert.Equal(RegistrationStatus.NotRegistered, outcome.Status);
        Assert.Equal(refusal, outcome.Refusal);
    }

    // A refused update leaves the earlier registration in place and still delivering there.
    [Fact]
    public async Task AFailedUpdateNamesTheAddressTheInstanceStillHolds()
    {
        var client = ClientAnswering(
            listBefore: ListHolding(Address), listAfter: ListHolding(Address));
        client.Answering(
            nameof(IWhisparrClient.UpdateNotificationAsync),
            RecordingWhisparrClient.Json(
                500, new JsonObject { ["message"] = "Connection refused (media.example.com:443)" }
                    .ToJsonString()));

        var outcome = await PortOver(client)
            .RegisterAsync(Bound(client), [MovedAddress], Secret, TestCt);

        Assert.Equal(RegistrationStatus.NotRegistered, outcome.Status);
        Assert.Equal(
            "the write answered 500: Connection refused (media.example.com:443); the instance still "
                + "holds 'http://cove:5073/api/extensions/com.alextomas955.whisparrsync/callback' under "
                + "this name",
            outcome.Refusal);
    }

    // A proxy in front of the instance answers a failed write with a page of its own. The answer is
    // read for a validation refusal and for an error message, and logged once rather than per read.
    [Fact]
    public async Task AWriteAnsweredWithSomethingOtherThanJsonIsLoggedOnce()
    {
        var client = ClientAnswering(listBefore: "[]", listAfter: "[]");
        client.Answering(
            nameof(IWhisparrClient.CreateNotificationAsync),
            RecordingWhisparrClient.Json(502, "<html><body>Bad Gateway</body></html>"));
        var log = new CapturingLogger<NotificationPort>();

        var outcome = await new NotificationPort(TestWhisparrClient.SourceOf(client), Route, log)
            .RegisterAsync(Bound(client), [Address], Secret, TestCt);

        Assert.Equal(RegistrationStatus.NotRegistered, outcome.Status);
        Assert.Single(log.Entries, entry => entry.EventId == 2139);
    }

    [Fact]
    public async Task TheRegistrationCarriesTheSecretInTheHeadersField()
    {
        var client = ClientAnswering(listBefore: "[]", listAfter: ListHolding(Address));

        await PortOver(client)
            .RegisterAsync(Bound(client), [Address], Secret, TestCt);

        var body = client.IdAndBodyCalls
            .Single(call => call.Verb == nameof(IWhisparrClient.CreateNotificationAsync))
            .Body!;
        var fields = (JsonArray)body["fields"]!;

        Assert.Equal(
            "url method headers",
            string.Join(' ', fields.Select(field => field!["name"]!.GetValue<string>())));
        // What the number names is not established. What is established is that deliveries arrived
        // with the method field set to this.
        Assert.Equal(
            1,
            fields.Single(field => field!["name"]!.GetValue<string>() == "method")!["value"]!
                .GetValue<int>());
        Assert.DoesNotContain(Secret, UrlFieldOf(body), StringComparison.Ordinal);
        Assert.Contains(Secret, body.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheTriggerFlagsComeFromTheSchemaEntryWithTheSelfRaisedOnesOff()
    {
        var client = ClientAnswering(listBefore: "[]", listAfter: ListHolding(Address));

        await PortOver(client)
            .RegisterAsync(Bound(client), [Address], Secret, TestCt);

        var body = (JsonObject)client.IdAndBodyCalls
            .Single(call => call.Verb == nameof(IWhisparrClient.CreateNotificationAsync))
            .Body!;

        Assert.True(body["onDownload"]!.GetValue<bool>());
        Assert.True(body["onRename"]!.GetValue<bool>());
        Assert.False(body["onHealthIssue"]!.GetValue<bool>());
        Assert.False(body.ContainsKey("supportsOnDownload"));
    }

    [Fact]
    public async Task TheImplementationIdentifiersAreEchoedFromTheSchema()
    {
        var client = ClientAnswering(listBefore: "[]", listAfter: ListHolding(Address));
        client.Answering(
            nameof(IWhisparrClient.ReadNotificationSchemaAsync),
            RecordingWhisparrClient.Json(
                200,
                """
                [{"implementation":"Webhook","implementationName":"An Echoed Name",
                  "configContract":"AnEchoedContract","onDownload":false,"fields":[]}]
                """));

        await PortOver(client)
            .RegisterAsync(Bound(client), [Address], Secret, TestCt);

        var body = client.IdAndBodyCalls
            .Single(call => call.Verb == nameof(IWhisparrClient.CreateNotificationAsync))
            .Body!;

        Assert.Equal("An Echoed Name", body["implementationName"]!.GetValue<string>());
        Assert.Equal("AnEchoedContract", body["configContract"]!.GetValue<string>());
        Assert.Equal("Cove Whisparr Sync", body["name"]!.GetValue<string>());
    }

    [Fact]
    public async Task AnInstanceHoldingNoRegistrationReadsAsNotRegistered()
    {
        var client = new RecordingWhisparrClient().Answering(
            nameof(IWhisparrClient.ListNotificationsAsync), RecordingWhisparrClient.Json(200, "[]"));

        var outcome = await PortOver(client)
            .ReadAsync(Bound(client), TestCt);

        Assert.Equal(RegistrationStatus.NotRegistered, outcome.Status);
        Assert.Null(outcome.StoredAddress);
    }

    // A reading is the instance's answer about its own list. An error, an unauthorised refusal or a
    // body that is not a list says nothing about whether the registration is there, and a caller
    // that recorded such an answer as an absence would report a registered instance as bare.
    [Theory]
    [InlineData(401, "{\"message\":\"Unauthorized\"}")]
    [InlineData(404, "")]
    [InlineData(500, "{}")]
    [InlineData(200, "{\"message\":\"not a list\"}")]
    public async Task AnAnswerThatIsNotAListSettlesNothing(int status, string body)
    {
        var binding = new WhisparrBinding(Instance, ApiKey);
        var client = new RecordingWhisparrClient(binding);
        client.Answering(
            nameof(IWhisparrClient.ListNotificationsAsync),
            RecordingWhisparrClient.Json(status, body));

        var outcome = await PortOver(client)
            .ReadAsync(binding, TestCt);

        Assert.Equal(RegistrationStatus.NotCheckedYet, outcome.Status);
        Assert.Null(outcome.StoredAddress);
    }

    [Fact]
    public async Task AListWithoutThisProductsEntryReadsAsNotRegistered()
    {
        var binding = new WhisparrBinding(Instance, ApiKey);
        var client = new RecordingWhisparrClient(binding);
        client.Answering(
            nameof(IWhisparrClient.ListNotificationsAsync),
            RecordingWhisparrClient.Json(200, """[{"id":3,"name":"Somebody Else","fields":[]}]"""));

        var outcome = await PortOver(client)
            .ReadAsync(binding, TestCt);

        Assert.Equal(RegistrationStatus.NotRegistered, outcome.Status);
    }

    [Fact]
    public async Task AListHoldingThisProductsEntryReadsAsRegisteredAtItsAddress()
    {
        var binding = new WhisparrBinding(Instance, ApiKey);
        var client = new RecordingWhisparrClient(binding);
        client.Answering(
            nameof(IWhisparrClient.ListNotificationsAsync),
            RecordingWhisparrClient.Json(200, ListHolding(Address)));

        var outcome = await PortOver(client)
            .ReadAsync(binding, TestCt);

        Assert.Equal(RegistrationStatus.Registered, outcome.Status);
        Assert.Equal(Address, outcome.StoredAddress);
    }

    // A webhook added by hand in Whisparr carries the name the person gave it and the secret in its
    // address.
    [Fact]
    public async Task AWebhookAddedByHandIsFoundByItsAddress()
    {
        var binding = new WhisparrBinding(Instance, ApiKey);
        var client = new RecordingWhisparrClient(binding);
        client.Answering(
            nameof(IWhisparrClient.ListNotificationsAsync),
            RecordingWhisparrClient.Json(
                200,
                $$"""
                [{"id":3,"name":"Somebody Else","implementation":"Webhook",
                  "fields":[{"name":"url","value":"http://other:8080/hook"}]},
                 {"id":4,"name":"Cove","implementation":"Webhook",
                  "fields":[{"name":"url","value":"{{Address}}?s=abc"}]}]
                """));

        var outcome = await PortOver(client).ReadAsync(binding, TestCt);

        Assert.Equal(RegistrationStatus.Registered, outcome.Status);
        Assert.Equal(Address + "?s=abc", outcome.StoredAddress);
    }

    private static RecordingWhisparrClient ClientAnswering(
        string listBefore, string listAfter)
    {
        var client = new RecordingWhisparrClient(new WhisparrBinding(Instance, ApiKey));
        client.Answering(
            nameof(IWhisparrClient.ReadNotificationSchemaAsync),
            RecordingWhisparrClient.Json(200, Schema));
        client.Answering(
            nameof(IWhisparrClient.ListNotificationsAsync),
            RecordingWhisparrClient.Json(200, listBefore),
            RecordingWhisparrClient.Json(200, listAfter));
        client.Answering(
            nameof(IWhisparrClient.CreateNotificationAsync), RecordingWhisparrClient.Json(201, "{}"));
        client.Answering(
            nameof(IWhisparrClient.UpdateNotificationAsync), RecordingWhisparrClient.Json(202, "{}"));
        return client.Reaching(Address).Reaching(MovedAddress);
    }

    private static NotificationPort PortOver(RecordingWhisparrClient client)
        => new(TestWhisparrClient.SourceOf(client), Route, NullLogger<NotificationPort>.Instance);

    private static WhisparrBinding Bound(RecordingWhisparrClient client) => client.Binding;

    private static string? UrlFieldOf(JsonNode body)
        => ((JsonArray)body["fields"]!)
            .OfType<JsonObject>()
            .FirstOrDefault(field => field["name"]!.GetValue<string>() == "url")?["value"]
            ?.GetValue<string>();
}
