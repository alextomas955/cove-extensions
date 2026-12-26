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

    // The instance's test of the address delivered.
    public static RecordingWhisparrClient Reaching(
        this RecordingWhisparrClient client, string callbackAddress)
    {
        client.NotificationTests[callbackAddress] = RecordingWhisparrClient.Json(200, "");
        return client;
    }
}
