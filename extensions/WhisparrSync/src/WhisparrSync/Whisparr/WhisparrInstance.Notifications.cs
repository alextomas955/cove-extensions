using System.Globalization;
using System.Text.Json.Nodes;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

// The webhook connection this product registers on the instance, and the secret it carries.
// The verbs are hand-composed rather than sent through the generated client, which models the
// notification body as a fixed member set and would drop whatever it does not name.
internal sealed partial class WhisparrInstance
{
    public Task<WhisparrResponse> ReadNotificationSchemaAsync(CancellationToken ct)
        => GeneratedReadAsync(api => api.Api<WhisparrApi.INotificationApi>().GetNotificationSchemaAsync(ct));

    public Task<WhisparrResponse> ListNotificationsAsync(CancellationToken ct)
        => GeneratedReadAsync(api => api.Api<WhisparrApi.INotificationApi>().GetNotificationAsync(ct));

    public Task<WhisparrResponse> CreateNotificationAsync(JsonNode body, CancellationToken ct)
        => ActAsync(HttpMethod.Post, NotificationPath, body, ct);

    public Task<WhisparrResponse> UpdateNotificationAsync(int id, JsonNode body, CancellationToken ct)
        => ActAsync(
            HttpMethod.Put,
            string.Create(CultureInfo.InvariantCulture, $"{NotificationPath}/{id}"),
            body,
            ct);

    public Task<WhisparrResponse> TestNotificationAsync(JsonNode body, CancellationToken ct)
        => ActAsync(HttpMethod.Post, NotificationPath + "/test", body, ct);
}
