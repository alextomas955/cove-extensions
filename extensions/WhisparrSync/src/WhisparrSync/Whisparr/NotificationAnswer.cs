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

    // Read off the shape rather than the status: a list route and a validation refusal both answer
    // an array.
    internal bool IsList => _body is JsonArray;

    // The webhook entry of the schema, or null where this Whisparr offers none.
    internal WebhookBody? WebhookOffered => WebhookBody.OfferedIn(Entries);

    // Keyed on the named property and the error code and on nothing else.
    internal bool SaysTheNameIsInUse
        => Entries.FirstOrDefault() is { } first
            && WhisparrPayloadReader.Text(first, "propertyName") == DuplicateNameProperty
            && WhisparrPayloadReader.Text(first, "errorCode") == DuplicateNameErrorCode;

    private IEnumerable<JsonObject> Entries => (_body as JsonArray ?? []).OfType<JsonObject>();

    // Each answer is parsed once, so one that is not JSON is logged once. An empty body is no answer
    // rather than an unreadable one.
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

    // This extension's own entry in the list, or null where it holds none.
    internal WebhookBody? RegistrationFor(string callbackRoute)
        => WebhookBody.RegistrationIn(Entries, callbackRoute);

    // Whisparr's own text in an error answer, with the secret taken out, or null where it gave none.
    // v5 tests a webhook before it saves it, and an address it cannot reach fails that test as an
    // error whose message names the failure.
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
