using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using WhisparrSync.Diagnostics;

namespace WhisparrSync.Whisparr;

/// <summary>What Whisparr said on one of its connection routes.</summary>
internal sealed class NotificationAnswer
{
    // The property name and error code a duplicate-name refusal reports.
    private const string DuplicateNameProperty = "Name";

    private const string DuplicateNameErrorCode = "PredicateValidator";

    private readonly JsonNode? _body;

    private NotificationAnswer(JsonNode? body) => _body = body;

    // Read off the body, because a list route and a validation refusal both answer an array.
    internal bool IsList => _body is JsonArray;

    // Null where this Whisparr offers no webhook.
    internal WebhookBody? WebhookOffered => WebhookBody.OfferedIn(Entries);

    internal bool SaysTheNameIsInUse
        => Entries.FirstOrDefault() is { } first
            && WhisparrPayloadReader.Text(first, "propertyName") == DuplicateNameProperty
            && WhisparrPayloadReader.Text(first, "errorCode") == DuplicateNameErrorCode;

    private IEnumerable<JsonObject> Entries => (_body as JsonArray ?? []).OfType<JsonObject>();

    // Each answer is parsed once, so one that is not JSON is logged once. An empty body is no
    // answer rather than an unreadable one.
    internal static NotificationAnswer Parse(WhisparrAnswer<string> answered, ILogger log)
    {
        if (string.IsNullOrWhiteSpace(answered.Value))
        {
            return new NotificationAnswer(null);
        }

        try
        {
            return new NotificationAnswer(JsonNode.Parse(answered.Value));
        }
        catch (JsonException)
        {
            WhisparrSyncLog.NotificationAnswerUnreadable(log, answered.StatusCode);
            return new NotificationAnswer(null);
        }
    }

    // Null where the list holds no entry of this extension.
    internal WebhookBody? RegistrationFor(string callbackRoute)
        => WebhookBody.RegistrationIn(Entries, callbackRoute);

    // Whisparr's own text in an error answer, with the secret taken out, or null where it gave
    // none. Whisparr tests a webhook before it saves it, and an address it cannot reach fails that
    // test with a message that names the failure.
    internal string? SaidWithout(string secret)
    {
        var said = _body is JsonObject error
            ? WhisparrPayloadReader.NonBlankText(error, "message")
            : Entries
                .Select(failure => WhisparrPayloadReader.NonBlankText(failure, "errorMessage"))
                .FirstOrDefault(message => message is not null);
        return said?.Replace(secret, "(secret)", StringComparison.Ordinal).Trim();
    }
}
