using System.Text.Json;
using System.Text.Json.Nodes;

namespace WhisparrSync.Whisparr;

/// <summary>One webhook as Whisparr's connection routes spell it.</summary>
/// <remarks>
/// A webhook whose address ends in this extension's own callback route is this extension's, whatever
/// it is named.
/// </remarks>
internal sealed class WebhookBody
{
    // The custom header the registration asks the instance to send the secret under, which is what
    // this product's own callbacks are recognised by.
    internal const string SecretHeaderName = "X-Cove-Whisparr-Sync-Secret";

    // The registration is found again by this name first, so changing it leaves the old registration
    // in place and delivering, and creates a second. The instance does not refuse a second entry
    // under this name when the address matches, so its callers register one at a time.
    private const string RegistrationName = "Cove Whisparr Sync";

    private const string FieldsMember = "fields";

    private const string ValueMember = "value";

    private const string UrlField = "url";

    private const string MethodField = "method";

    // The Webhook connection's list-of-headers field, which carries the secret as a custom request
    // header.
    private const string HeadersField = "headers";

    // The schema's select value for POST.
    private const int PostMethod = 1;

    private const string WebhookImplementation = "Webhook";

    // A trigger the instance raises on its own schedule says nothing about its library, so those are
    // left off. Everything else the instance's own schema declares is subscribed.
    private static bool IsSelfRaised(string flag)
        => flag.Contains("health", StringComparison.OrdinalIgnoreCase)
            || flag.Contains("applicationupdate", StringComparison.OrdinalIgnoreCase);

    // Whisparr sends an import under the first, and only with the second on when the file replaces
    // one it already held.
    private static readonly string[] ImportTriggers = ["onDownload", "onUpgrade"];

    private WebhookBody(JsonObject json) => Json = json;

    internal JsonObject Json { get; }

    // The address Whisparr calls, or null where the entry has none.
    internal string? Address => FieldValue(Json, UrlField)?.ToString();

    internal int Id
        => WhisparrPayloadReader.PositiveId(Json)
            ?? throw new InvalidOperationException(
                "A listed notification carried no id, so there is nothing to update in place.");

    private static bool IsWebhook(JsonObject entry)
        => WhisparrPayloadReader.Text(entry, "implementation") == WebhookImplementation;

    internal static WebhookBody? OfferedIn(IEnumerable<JsonObject> kinds)
        => kinds.FirstOrDefault(IsWebhook) is { } schema ? new WebhookBody(schema) : null;

    // A webhook added by hand carries whatever name the person gave it, so an entry is also this
    // extension's when it is a Webhook calling this extension's route.
    internal static WebhookBody? RegistrationIn(IEnumerable<JsonObject> list, string callbackRoute)
        => (list.FirstOrDefault(entry => WhisparrPayloadReader.Text(entry, "name") == RegistrationName)
            ?? list.FirstOrDefault(entry => Calls(entry, callbackRoute))) is { } listed
                ? new WebhookBody(listed)
                : null;

    private static bool Calls(JsonObject entry, string callbackRoute)
        => IsWebhook(entry)
            && FieldValue(entry, UrlField) is JsonValue url
            && url.TryGetValue<string>(out var text)
            && Uri.TryCreate(text, UriKind.Absolute, out var parsed)
            && parsed.AbsolutePath.TrimEnd('/').EndsWith(callbackRoute, StringComparison.OrdinalIgnoreCase);

    // The implementation identifiers and the trigger flags are echoed from the schema entry the
    // instance returned, never written as literals.
    internal WebhookBody Created(string callbackAddress, string secret)
    {
        var body = new JsonObject
        {
            ["name"] = RegistrationName,
            ["implementation"] = Json["implementation"]?.DeepClone(),
            ["implementationName"] = Json["implementationName"]?.DeepClone(),
            ["configContract"] = Json["configContract"]?.DeepClone(),
            ["tags"] = new JsonArray(),
        };

        foreach (var flag in TriggerFlagsOf(Json))
        {
            body[flag] = !IsSelfRaised(flag);
        }

        body[FieldsMember] = FieldsFor(callbackAddress, secret);
        return new WebhookBody(body);
    }

    // Built from what the instance returned rather than from a fresh object, so fields that build
    // carries and this one does not survive the write. The import triggers are turned on, because an
    // entry without them delivers no import. Every other trigger stays as the person set it.
    internal WebhookBody Updated(string callbackAddress, string secret)
    {
        var body = (JsonObject)Json.DeepClone();
        var replacing = FieldsFor(callbackAddress, secret)
            .OfType<JsonObject>()
            .ToDictionary(field => WhisparrPayloadReader.Text(field, "name")!, field => field, StringComparer.Ordinal);

        if (FieldValue(Json, HeadersField) is JsonArray held && replacing[HeadersField][ValueMember] is JsonArray sent)
        {
            foreach (var header in held.OfType<JsonObject>().Where(IsNotTheSecret))
            {
                sent.Add(header.DeepClone());
            }
        }

        foreach (var trigger in ImportTriggers.Where(body.ContainsKey))
        {
            body[trigger] = true;
        }

        var fields = body[FieldsMember] as JsonArray ?? [];
        var merged = new JsonArray();
        foreach (var field in fields.OfType<JsonObject>())
        {
            var name = WhisparrPayloadReader.Text(field, "name");
            if (name is not null && replacing.Remove(name, out var replacement))
            {
                merged.Add(replacement.DeepClone());
                continue;
            }

            merged.Add(field.DeepClone());
        }

        foreach (var added in replacing.Values)
        {
            merged.Add(added.DeepClone());
        }

        body[FieldsMember] = merged;
        return new WebhookBody(body);
    }

    private static bool IsNotTheSecret(JsonObject header)
        => !string.Equals(
            WhisparrPayloadReader.Text(header, "key"), SecretHeaderName, StringComparison.OrdinalIgnoreCase);

    private static JsonArray FieldsFor(string callbackAddress, string secret)
        =>
        [
            new JsonObject { ["name"] = UrlField, [ValueMember] = callbackAddress },
            new JsonObject { ["name"] = MethodField, [ValueMember] = PostMethod },
            new JsonObject
            {
                ["name"] = HeadersField,
                [ValueMember] = new JsonArray
                {
                    new JsonObject
                    {
                        ["key"] = SecretHeaderName,
                        [ValueMember] = secret,
                    },
                },
            },
        ];

    // Every boolean the schema entry declares that is a trigger rather than a supports-* report.
    private static IEnumerable<string> TriggerFlagsOf(JsonObject schema)
        => schema
            .Where(member =>
                member.Value?.GetValueKind() is JsonValueKind.True or JsonValueKind.False
                && !member.Key.StartsWith("supports", StringComparison.OrdinalIgnoreCase))
            .Select(member => member.Key);

    private static JsonNode? FieldValue(JsonObject entry, string name)
        => (entry[FieldsMember] as JsonArray)?
            .OfType<JsonObject>()
            .FirstOrDefault(field => WhisparrPayloadReader.Text(field, "name") == name)?[ValueMember];
}
