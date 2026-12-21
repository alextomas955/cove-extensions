using System.Text.Json.Nodes;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.TestSupport;

// An instance answering a first registration: it declares the Webhook connection, lists no entry
// under this product's name, takes the create, and then lists the address it was sent.
internal static class RegisteringInstance
{
    public const string Schema =
        """
        [{"implementation":"Webhook","implementationName":"Webhook","configContract":"WebhookSettings",
          "onDownload":false,"supportsOnDownload":true,
          "fields":[{"name":"url"},{"name":"method"},{"name":"headers"}]}]
        """;

    public static string ListHolding(string url)
        => $$"""
        [{"id":7,"name":"Cove Whisparr Sync","fields":[{"name":"url","value":"{{url}}"}]}]
        """;

    public static RecordingWhisparrClient TakingARegistrationOf(
        this RecordingWhisparrClient client, string callbackAddress)
        => client
            .Reaching(callbackAddress)
            .Answering(
                nameof(IWhisparrClient.ReadNotificationSchemaAsync),
                RecordingWhisparrClient.Json(200, Schema))
            .Answering(
                nameof(IWhisparrClient.ListNotificationsAsync),
                RecordingWhisparrClient.Json(200, "[]"),
                RecordingWhisparrClient.Json(200, ListHolding(callbackAddress)))
            .Answering(
                nameof(IWhisparrClient.CreateNotificationAsync),
                RecordingWhisparrClient.Json(201, "{}"));

    // The instance's test of the address delivered.
    public static RecordingWhisparrClient Reaching(
        this RecordingWhisparrClient client, string callbackAddress)
    {
        client.NotificationTests[callbackAddress] = RecordingWhisparrClient.Json(200, "");
        return client;
    }
}

// Runs a case's competing write while the create is in flight, as a delivery or a settings save
// committed in that window does.
internal sealed class CreateInFlightClient(IWhisparrClient inner, Func<CancellationToken, Task> during)
    : DelegatingWhisparrClient(inner)
{
    public override async Task<WhisparrResponse> CreateNotificationAsync(
        JsonNode body, CancellationToken ct)
    {
        await during(ct);
        return await base.CreateNotificationAsync(body, ct);
    }
}
