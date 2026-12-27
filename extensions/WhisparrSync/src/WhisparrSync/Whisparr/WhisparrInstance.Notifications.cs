using System.Globalization;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

// The writes are hand-composed, because the generated client models the body as a fixed member set
// and would drop whatever it does not name.
internal sealed partial class WhisparrInstance
{
    /// <summary>
    /// The schema declares the kinds of connection Whisparr offers and what each can be told.
    /// </summary>
    public Task<WhisparrAnswer<string>> ReadNotificationSchemaAsync(CancellationToken ct)
        => GeneratedReadAsync(
            (WhisparrApi.NotificationApi api) => api.GetNotificationSchemaAsync(ct), ct, about: Connections);

    public Task<WhisparrAnswer<string>> ListNotificationsAsync(CancellationToken ct)
        => GeneratedReadAsync(
            (WhisparrApi.NotificationApi api) => api.GetNotificationAsync(ct), ct, about: Connections);

    /// <summary>
    /// Never sent again on a failure, because a refusal of a duplicate name cannot be told from a
    /// real one.
    /// </summary>
    public Task<WhisparrAnswer<string>> CreateNotificationAsync(WebhookBody body, CancellationToken ct)
        => ActAsync(HttpMethod.Post, NotificationPath, body.Json, Connections, ct);

    public Task<WhisparrAnswer<string>> UpdateNotificationAsync(int id, WebhookBody body, CancellationToken ct)
        => ActAsync(
            HttpMethod.Put,
            string.Create(CultureInfo.InvariantCulture, $"{NotificationPath}/{id}"),
            body.Json,
            Connections,
            ct);

    /// <summary>
    /// Whisparr sends its test event and saves nothing. It answers 2xx once the address took the
    /// event, 400 with a list of validation failures when the address answered with an error, and
    /// 500 with a message when it made no connection.
    /// </summary>
    public Task<WhisparrAnswer<string>> TestNotificationAsync(WebhookBody body, CancellationToken ct)
        => ActAsync(HttpMethod.Post, NotificationPath + "/test", body.Json, Connections, ct);
}
