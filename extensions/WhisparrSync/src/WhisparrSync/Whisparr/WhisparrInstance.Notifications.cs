using System.Globalization;
using System.Text.Json.Nodes;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

// The webhook connection this product registers on the instance, and the secret it carries.
// The verbs are hand-composed rather than sent through the generated client, which models the
// notification body as a fixed member set and would drop whatever it does not name.
internal sealed partial class WhisparrInstance
{
    /// <summary>Reads the notification schema, which declares what a connection can be told.</summary>
    /// <exception cref="HttpRequestException">The request produced no response.</exception>
    /// <exception cref="IOException">
    /// The response ended before the length it declared. A body is read out of the response stream
    /// rather than buffered inside the send, so a dropped connection raises this rather than
    /// <see cref="HttpRequestException"/>. Both mean no whole answer arrived, so a caller containing
    /// one contains the other.
    /// </exception>
    /// <exception cref="TaskCanceledException">The request outlived the bound on one attempt.</exception>
    public Task<WhisparrResponse> ReadNotificationSchemaAsync(CancellationToken ct)
        => GeneratedReadAsync(api => api.Api<WhisparrApi.INotificationApi>().GetNotificationSchemaAsync(ct));

    /// <summary>Reads every notification the instance holds.</summary>
    /// <inheritdoc cref="ReadNotificationSchemaAsync" path="/exception"/>
    public Task<WhisparrResponse> ListNotificationsAsync(CancellationToken ct)
        => GeneratedReadAsync(api => api.Api<WhisparrApi.INotificationApi>().GetNotificationAsync(ct));

    /// <summary>Creates one notification.</summary>
    /// <remarks>
    /// Never re-issued on a failure. The instance refuses a duplicate name, but that refusal cannot
    /// be told from a real one, so no second attempt is made.
    /// </remarks>
    public Task<WhisparrResponse> CreateNotificationAsync(JsonNode body, CancellationToken ct)
        => ActAsync(HttpMethod.Post, NotificationPath, body, ct);

    /// <summary>Replaces the notification with <paramref name="id"/>.</summary>
    /// <inheritdoc cref="CreateNotificationAsync" path="/remarks"/>
    public Task<WhisparrResponse> UpdateNotificationAsync(int id, JsonNode body, CancellationToken ct)
        => ActAsync(
            HttpMethod.Put,
            string.Create(CultureInfo.InvariantCulture, $"{NotificationPath}/{id}"),
            body,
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
    public Task<WhisparrResponse> TestNotificationAsync(JsonNode body, CancellationToken ct)
        => ActAsync(HttpMethod.Post, NotificationPath + "/test", body, ct);
}
