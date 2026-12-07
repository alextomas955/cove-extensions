using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;

namespace WhisparrSync.Whisparr;

/// <summary>What one registration attempt turned out to be, read back off the instance.</summary>
/// <remarks>
/// The status is decided by re-reading the notification list after the write, never by the status of
/// the write. An acceptance says a request was well formed; it does not say the notification now
/// points anywhere. The refusal names the instance's own property name and error code.
/// </remarks>
public sealed record CallbackRegistrationOutcome(
    RegistrationStatus Status,
    string? StoredAddress,
    bool Created,
    string? Refusal);

/// <summary>Registers and reads back this extension's callback on one Whisparr instance.</summary>
public interface IWhisparrNotificationPort
{
    /// <summary>Registers <paramref name="callbackAddress"/>, creating or updating in place.</summary>
    /// <remarks>
    /// The secret travels in a request header the registration sets, never in the address. The
    /// binding is a parameter rather than held state: the connection is a stored setting, so an
    /// instance obtained ahead of the call would be one bound before that setting was read.
    /// </remarks>
    Task<CallbackRegistrationOutcome> RegisterAsync(
        WhisparrBinding binding, string callbackAddress, string secret, CancellationToken ct);

    /// <summary>Whether the instance holds this extension's registration, as it answers now.</summary>
    Task<CallbackRegistrationOutcome> ReadAsync(WhisparrBinding binding, CancellationToken ct);
}

internal sealed class NotificationPort(IWhisparrInstanceFactory instances, ILogger log)
    : IWhisparrNotificationPort
{
    // The registration is found again by this name alone, so changing it leaves the old registration
    // in place and delivering, and creates a second. The instance does not refuse a second entry
    // under this name when the address matches, so RegistrationGate serialises find-then-write.
    internal const string RegistrationName = "Cove Whisparr Sync";

    internal const string UrlField = "url";

    internal const string MethodField = "method";

    // The Webhook connection's list-of-headers field, which carries the secret as a custom request
    // header.
    internal const string HeadersField = "headers";

    // The schema's select value for POST.
    internal const int PostMethod = 1;

    internal const string WebhookImplementation = "Webhook";

    // The property name and error code a duplicate-name refusal reports.
    internal const string DuplicateNameProperty = "Name";

    internal const string DuplicateNameErrorCode = "PredicateValidator";

    // A trigger the instance raises on its own schedule says nothing about its library, so those are
    // left off. Everything else the instance's own schema declares is subscribed.
    private static bool IsSelfRaised(string flag)
        => flag.Contains("health", StringComparison.OrdinalIgnoreCase)
            || flag.Contains("applicationupdate", StringComparison.OrdinalIgnoreCase);

    public async Task<CallbackRegistrationOutcome> RegisterAsync(
        WhisparrBinding binding, string callbackAddress, string secret, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentException.ThrowIfNullOrWhiteSpace(callbackAddress);
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);

        var instance = instances.Bound(binding);
        var schema = await ReadWebhookSchemaAsync(instance, ct).ConfigureAwait(false);
        if (schema is null)
        {
            return new CallbackRegistrationOutcome(
                RegistrationStatus.NotCheckedYet, null, false, "the instance declared no Webhook connection");
        }

        var listed = await FindRegistrationAsync(instance, ct).ConfigureAwait(false);
        var created = listed is null;

        var written = listed is null
            ? await instance.CreateNotificationAsync(
                CreateBody(schema, callbackAddress, secret), ct).ConfigureAwait(false)
            : await instance.UpdateNotificationAsync(
                IdOf(listed),
                UpdateBody(listed, callbackAddress, secret),
                ct).ConfigureAwait(false);

        // The read-back is the answer. The write's status is read only to name a refusal the
        // read-back would otherwise report as a bare absence.
        var readBack = await ReadAsync(binding, ct).ConfigureAwait(false);
        var refusal = readBack.Status == RegistrationStatus.Registered
            && string.Equals(readBack.StoredAddress, callbackAddress, StringComparison.Ordinal)
                ? null
                : RefusalOf(written, secret, readBack.StoredAddress, callbackAddress);

        if (refusal is not null)
        {
            WhisparrSyncLog.CallbackRegistrationDidNotTake(log, written.StatusCode);
        }

        return readBack with
        {
            Created = created,
            Refusal = refusal,
            Status = refusal is null ? RegistrationStatus.Registered : RegistrationStatus.NotRegistered,
        };
    }

    public async Task<CallbackRegistrationOutcome> ReadAsync(
        WhisparrBinding binding, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(binding);

        // An answer that is not a list settles nothing and is not an absent registration. A caller
        // recording this reading would otherwise write "not registered" whenever the key was turned
        // down or the route answered an error, which is the reading a registered instance least
        // deserves.
        var answered = await instances.Bound(binding).ListNotificationsAsync(ct).ConfigureAwait(false);
        if (Parsed(answered) is not JsonArray list)
        {
            return new CallbackRegistrationOutcome(RegistrationStatus.NotCheckedYet, null, false, null);
        }

        return RegistrationIn(list) is not { } listed
            ? new CallbackRegistrationOutcome(RegistrationStatus.NotRegistered, null, false, null)
            : new CallbackRegistrationOutcome(
                RegistrationStatus.Registered, FieldValue(listed, UrlField)?.ToString(), false, null);
    }

    private async Task<JsonObject?> ReadWebhookSchemaAsync(
        IWhisparrClient instance, CancellationToken ct)
    {
        var answered = await instance.ReadNotificationSchemaAsync(ct).ConfigureAwait(false);
        return (Parsed(answered) as JsonArray)?
            .OfType<JsonObject>()
            .FirstOrDefault(entry => StringOf(entry, "implementation") == WebhookImplementation);
    }

    private async Task<JsonObject?> FindRegistrationAsync(
        IWhisparrClient instance, CancellationToken ct)
    {
        var answered = await instance.ListNotificationsAsync(ct).ConfigureAwait(false);
        return Parsed(answered) is JsonArray list ? RegistrationIn(list) : null;
    }

    private static JsonObject? RegistrationIn(JsonArray list)
        => list
            .OfType<JsonObject>()
            .FirstOrDefault(entry => StringOf(entry, "name") == RegistrationName);

    // The implementation identifiers and the trigger flags are echoed from the schema entry the
    // instance returned, never written as literals.
    private static JsonObject CreateBody(
        JsonObject schema, string callbackAddress, string secret)
    {
        var body = new JsonObject
        {
            ["name"] = RegistrationName,
            ["implementation"] = schema["implementation"]?.DeepClone(),
            ["implementationName"] = schema["implementationName"]?.DeepClone(),
            ["configContract"] = schema["configContract"]?.DeepClone(),
            ["tags"] = new JsonArray(),
        };

        foreach (var flag in TriggerFlagsOf(schema))
        {
            body[flag] = !IsSelfRaised(flag);
        }

        body["fields"] = FieldsFor(callbackAddress, secret);
        return body;
    }

    // Built from what the instance returned rather than from a fresh object, so fields that build
    // carries and this one does not survive the write.
    private static JsonObject UpdateBody(
        JsonObject listed, string callbackAddress, string secret)
    {
        var body = (JsonObject)listed.DeepClone();
        var replacing = FieldsFor(callbackAddress, secret)
            .OfType<JsonObject>()
            .ToDictionary(field => StringOf(field, "name")!, field => field, StringComparer.Ordinal);

        var fields = body["fields"] as JsonArray ?? [];
        var merged = new JsonArray();
        foreach (var field in fields.OfType<JsonObject>())
        {
            var name = StringOf(field, "name");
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

        body["fields"] = merged;
        return body;
    }

    private static JsonArray FieldsFor(string callbackAddress, string secret)
        =>
        [
            new JsonObject { ["name"] = UrlField, ["value"] = callbackAddress },
            new JsonObject { ["name"] = MethodField, ["value"] = PostMethod },
            new JsonObject
            {
                ["name"] = HeadersField,
                ["value"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["key"] = CallbackSecret.CustomHeaderName,
                        ["value"] = secret,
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

    // The write's answer is read once, for the validation refusal and the error message alike.
    private string RefusalOf(
        WhisparrResponse written, string secret, string? storedAddress, string callbackAddress)
    {
        var body = Parsed(written);
        return RefusalIn(body)
            ?? StillHolding(ErrorMessageIn(written.StatusCode, body, secret), storedAddress)
            ?? DescribeMismatch(written.StatusCode, storedAddress, callbackAddress);
    }

    // Keyed on the named property and the error code and on nothing else.
    private static string? RefusalIn(JsonNode? body)
    {
        var first = (body as JsonArray)?.OfType<JsonObject>().FirstOrDefault();
        var property = first is null ? null : StringOf(first, "propertyName");
        var errorCode = first is null ? null : StringOf(first, "errorCode");
        if (property is null && errorCode is null)
        {
            return null;
        }

        return property == DuplicateNameProperty && errorCode == DuplicateNameErrorCode
            ? "the instance already holds a differently-addressed connection under this name"
            : $"the instance refused {property ?? "an unnamed property"} ({errorCode ?? "no error code"})";
    }

    // v5 tests a webhook before it saves it, and an address the instance cannot reach fails that
    // test as a 500 whose message names the failure. Only the message of an error answer is quoted,
    // with the secret taken out: an accepted write echoes the registration back, carrier fields
    // included.
    private static string? ErrorMessageIn(int status, JsonNode? body, string secret)
    {
        if (status < 400)
        {
            return null;
        }

        var message = body is JsonObject entry ? StringOf(entry, "message") : null;
        return string.IsNullOrWhiteSpace(message)
            ? null
            : $"the write answered {status}: "
                + message.Replace(secret, "(secret)", StringComparison.Ordinal);
    }

    // A refused update leaves the earlier registration in place and still delivering there.
    private static string? StillHolding(string? refused, string? storedAddress)
        => refused is null || storedAddress is null
            ? refused
            : $"{refused}; the instance still holds '{storedAddress}' under this name";

    // The write's status is named beside what the read-back found, because "accepted, and it did not
    // take" and "refused" send a user somewhere different.
    private static string DescribeMismatch(int writeStatus, string? storedAddress, string callbackAddress)
        => storedAddress is null
            ? $"the write answered {writeStatus} and the instance holds no connection under this name"
            : $"the write answered {writeStatus} and the instance holds '{storedAddress}' under this "
                + $"name rather than '{callbackAddress}'";

    private static int IdOf(JsonObject listed)
        => listed["id"] is JsonValue value && value.TryGetValue<int>(out var id)
            ? id
            : throw new InvalidOperationException(
                "A listed notification carried no id, so there is nothing to update in place.");

    // A member of another kind reads as null rather than throwing.
    private static string? StringOf(JsonObject entry, string name)
        => entry[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static JsonNode? FieldValue(JsonObject entry, string name)
        => (entry["fields"] as JsonArray)?
            .OfType<JsonObject>()
            .FirstOrDefault(field => StringOf(field, "name") == name)?["value"];

    // Read off the shape rather than the status: a list route and a validation refusal both answer
    // an array. Each answer is parsed once, so one that is not JSON is logged once. An empty body is
    // no answer rather than an unreadable one.
    private JsonNode? Parsed(WhisparrResponse answered)
    {
        if (string.IsNullOrWhiteSpace(answered.Body))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(answered.Body);
        }
        catch (JsonException)
        {
            WhisparrSyncLog.NotificationAnswerUnreadable(log, answered.StatusCode);
            return null;
        }
    }
}
