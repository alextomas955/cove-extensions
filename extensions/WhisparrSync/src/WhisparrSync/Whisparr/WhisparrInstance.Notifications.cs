using System.Globalization;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

// The webhook connection this product registers on the instance, and the secret it carries.
// The writes are hand-composed rather than sent through the generated client, which models the
// notification body as a fixed member set and would drop whatever it does not name.
internal sealed partial class WhisparrInstance
{
    /// <summary>Reads the notification schema, which declares what a connection can be told.</summary>
    public Task<WhisparrAnswer<string>> ReadNotificationSchemaAsync(CancellationToken ct)
        => GeneratedReadAsync(
            (WhisparrApi.NotificationApi api) => api.GetNotificationSchemaAsync(ct), ct, about: Connections);

    /// <summary>Reads every notification the instance holds.</summary>
    public Task<WhisparrAnswer<string>> ListNotificationsAsync(CancellationToken ct)
        => GeneratedReadAsync(
            (WhisparrApi.NotificationApi api) => api.GetNotificationAsync(ct), ct, about: Connections);

    /// <summary>Creates one notification.</summary>
    /// <remarks>
    /// Never re-issued on a failure. The instance refuses a duplicate name, but that refusal cannot
    /// be told from a real one, so no second attempt is made.
    /// </remarks>
    public Task<WhisparrAnswer<string>> CreateNotificationAsync(WebhookBody body, CancellationToken ct)
        => ActAsync(HttpMethod.Post, NotificationPath, body.Json, Connections, ct);

    /// <summary>Replaces the notification with <paramref name="id"/>.</summary>
    /// <inheritdoc cref="CreateNotificationAsync" path="/remarks"/>
    public Task<WhisparrAnswer<string>> UpdateNotificationAsync(int id, WebhookBody body, CancellationToken ct)
        => ActAsync(
            HttpMethod.Put,
            string.Create(CultureInfo.InvariantCulture, $"{NotificationPath}/{id}"),
            body.Json,
            Connections,
            ct);

    /// <summary>
    /// Asks the instance to send its test event to the notification <paramref name="body"/>
    /// describes. Nothing is saved.
    /// </summary>
    /// <remarks>
    /// The instance answers 2xx once the address took the event, 400 with a list of validation
    /// failures when the address answered with an error, and 500 with a message when it made no
    /// connection to the address.
    /// </remarks>
    public Task<WhisparrAnswer<string>> TestNotificationAsync(WebhookBody body, CancellationToken ct)
        => ActAsync(HttpMethod.Post, NotificationPath + "/test", body.Json, Connections, ct);
}
