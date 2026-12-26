using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;

namespace WhisparrSync.Whisparr;

/// <summary>What one registration attempt turned out to be, read back off the instance.</summary>
/// <remarks>
/// The status is decided by re-reading the notification list after an accepted write. An acceptance
/// alone says a request was well formed; it does not say the notification now points anywhere. The
/// refusal names the instance's own property name and error code.
/// <para>
/// <c>Tests</c> holds the instance's test of each address offered, in the order offered, up to and
/// including the first it reached. It is empty when the instance declared no Webhook connection.
/// When no test passed, nothing was written and the status is what the list read found.
/// </para>
/// </remarks>
public sealed record CallbackRegistrationOutcome(
    RegistrationStatus Status,
    string? StoredAddress,
    bool Created,
    string? Refusal)
{
    public IReadOnlyList<AddressTest> Tests { get; init; } = [];
}

/// <summary>The instance's test of one callback address.</summary>
/// <remarks><c>Reason</c> is null when the address took the test event.</remarks>
public sealed record AddressTest(string CallbackAddress, string? Reason);

/// <summary>Registers and reads back this extension's callback on one Whisparr instance.</summary>
/// <remarks>
/// <c>callbackRoute</c> is this extension's own callback route relative to the host root. A webhook
/// whose address ends in it is this extension's, whatever it is named.
/// </remarks>
internal sealed class NotificationPort(
    WhisparrClientSource instances, string callbackRoute, ILogger<NotificationPort> log)
{
    // The custom header the registration asks the instance to send the secret under, which is what
    // this product's own callbacks are recognised by.
    internal const string SecretHeaderName = "X-Cove-Whisparr-Sync-Secret";

    // The registration is found again by this name first, so changing it leaves the old registration
    // in place and delivering, and creates a second. The instance does not refuse a second entry
    // under this name when the address matches, so its callers register one at a time.
    internal const string RegistrationName = "Cove Whisparr Sync";

    private const string FieldsMember = "fields";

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

    // Whisparr sends an import under the first, and only with the second on when the file replaces
    // one it already held.
    private static readonly string[] ImportTriggers = ["onDownload", "onUpgrade"];

    // What a test that got no answer within the transport's bound reports, and a connection the
    // instance found nothing at.
    internal const string NoAnswer = "no answer";

    internal const string ConnectionRefused = "the connection was refused";

    // The prefixes the instance puts before the failure a webhook test met. They name the test, not
    // the failure.
    private static readonly string[] TestFailurePrefixes =
        ["Unable to send test message:", "Unable to post to webhook:"];

    // Long enough for the instance's own failure line, short enough to read beside an address.
    private const int ReasonChars = 200;

    // The instance tests every address offered, all at once, with the body the write would carry,
    // and the first offered that it reached is created or updated in place. The tests run together
    // because an address the instance cannot reach takes it longer than the transport's bound to give
    // up on, so the whole call stays within one attempt bound beside the reads and the write.
    //
    // The secret travels in a request header the registration sets, never in the address. The
    // binding is a parameter rather than held state: the connection is a stored setting, so an
    // instance obtained ahead of the call would be one bound before that setting was read.
    public async Task<CallbackRegistrationOutcome> RegisterAsync(
        WhisparrBinding binding, IReadOnlyList<string> callbackAddresses, string secret, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(callbackAddresses);
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);

        var instance = instances(binding);
        var offered = await AnsweredAsync(() => instance.ReadNotificationSchemaAsync(ct), binding, ct)
            .ConfigureAwait(false);
        if (offered is null)
        {
            return ListNotReturned;
        }

        if ((Parsed(offered) as JsonArray)?.OfType<JsonObject>().FirstOrDefault(IsWebhook) is not { } schema)
        {
            return new CallbackRegistrationOutcome(
                RegistrationStatus.NotCheckedYet, null, false, "the instance declared no Webhook connection");
        }

        // Without the list, an entry already there would be missed and a second one created.
        if (await ListAsync(instance, binding, ct).ConfigureAwait(false) is not { } list)
        {
            return ListNotReturned;
        }

        var listed = RegistrationIn(list);
        JsonObject BodyFor(string address)
            => listed is null
                ? CreateBody(schema, address, secret)
                : UpdateBody(listed, address, secret);

        var tests = await Task.WhenAll(callbackAddresses.Select(
            address => TestAsync(instance, binding, address, BodyFor(address), secret, ct))).ConfigureAwait(false);
        var reached = Array.FindIndex(tests, test => test.Reason is null);
        if (reached < 0)
        {
            return new CallbackRegistrationOutcome(
                listed is null ? RegistrationStatus.NotRegistered : RegistrationStatus.Registered,
                listed is null ? null : FieldValue(listed, UrlField)?.ToString(),
                false,
                null)
            { Tests = tests };
        }

        var registered = await WriteAsync(
            instance, binding, listed, BodyFor(callbackAddresses[reached]), callbackAddresses[reached], secret, ct)
            .ConfigureAwait(false);
        return registered with { Tests = tests[..(reached + 1)] };
    }

    private async Task<CallbackRegistrationOutcome> WriteAsync(
        WhisparrInstance instance,
        WhisparrBinding binding,
        JsonObject? listed,
        JsonObject body,
        string callbackAddress,
        string secret,
        CancellationToken ct)
    {
        var written = await AnsweredAsync(
            () => listed is null
                ? instance.CreateNotificationAsync(body, ct)
                : instance.UpdateNotificationAsync(IdOf(listed), body, ct),
            binding,
            ct).ConfigureAwait(false);

        // An accepted write is confirmed by the read-back. A refused update leaves the earlier entry,
        // which can hold this same address beside an older secret, so the address alone settles
        // nothing.
        var readBack = await ReadAsync(binding, ct).ConfigureAwait(false);
        if (readBack.Status is RegistrationStatus.NotCheckedYet)
        {
            return ListNotReturned;
        }

        if (written?.StatusCode is >= 200 and < 300
            && readBack.Status == RegistrationStatus.Registered
            && string.Equals(readBack.StoredAddress, callbackAddress, StringComparison.Ordinal))
        {
            return readBack with { Created = listed is null };
        }

        if (written is not null)
        {
            WhisparrSyncLog.CallbackRegistrationDidNotTake(log, written.StatusCode);
        }

        return readBack with
        {
            Created = listed is null,
            Refusal = RefusalOf(written, secret, readBack.StoredAddress, callbackAddress),
            Status = RegistrationStatus.NotRegistered,
        };
    }

    private async Task<AddressTest> TestAsync(
        WhisparrInstance instance,
        WhisparrBinding binding,
        string callbackAddress,
        JsonObject body,
        string secret,
        CancellationToken ct)
    {
        var answered = await AnsweredAsync(() => instance.TestNotificationAsync(body, ct), binding, ct)
            .ConfigureAwait(false);
        var reason = answered switch
        {
            null => NoAnswer,
            { StatusCode: >= 200 and < 300 } => null,
            _ => TestFailureOf(answered, secret),
        };
        if (reason is not null)
        {
            WhisparrSyncLog.CallbackAddressNotReached(log, callbackAddress, reason);
        }

        return new AddressTest(callbackAddress, reason);
    }

    // A failed connection answers 500 with the socket's message. An address that answered with an
    // error status answers 400 with the validation failure the test raised.
    private string TestFailureOf(WhisparrResponse answered, string secret)
    {
        var body = Parsed(answered);
        var said = body switch
        {
            JsonArray failures => failures.OfType<JsonObject>()
                .Select(failure => WhisparrPayloadReader.Text(failure, "errorMessage"))
                .FirstOrDefault(message => !string.IsNullOrWhiteSpace(message)),
            JsonObject error => WhisparrPayloadReader.Text(error, "message"),
            _ => null,
        };
        if (string.IsNullOrWhiteSpace(said))
        {
            return string.Create(
                CultureInfo.InvariantCulture, $"Whisparr answered {answered.StatusCode}");
        }

        if (said.StartsWith("Connection refused", StringComparison.OrdinalIgnoreCase))
        {
            return ConnectionRefused;
        }

        if (said.StartsWith("Host is unreachable", StringComparison.OrdinalIgnoreCase)
            || said.StartsWith("No route to host", StringComparison.OrdinalIgnoreCase)
            || said.StartsWith("Network is unreachable", StringComparison.OrdinalIgnoreCase))
        {
            return NoAnswer;
        }

        var text = said.Replace(secret, "(secret)", StringComparison.Ordinal).Trim();
        foreach (var prefix in TestFailurePrefixes)
        {
            if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                text = text[prefix.Length..].TrimStart();
            }
        }

        return text.Length <= ReasonChars ? text : text[..ReasonChars].TrimEnd() + "…";
    }

    // Whether the instance holds this extension's registration, as it answers now.
    public async Task<CallbackRegistrationOutcome> ReadAsync(
        WhisparrBinding binding, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(binding);

        // An answer that is not a list settles nothing and is not an absent registration. A caller
        // recording this reading would otherwise write "not registered" whenever the key was turned
        // down or the route answered an error, which is the reading a registered instance least
        // deserves.
        if (await ListAsync(instances(binding), binding, ct).ConfigureAwait(false) is not { } list)
        {
            return new CallbackRegistrationOutcome(RegistrationStatus.NotCheckedYet, null, false, null);
        }

        return RegistrationIn(list) is not { } listed
            ? new CallbackRegistrationOutcome(RegistrationStatus.NotRegistered, null, false, null)
            : new CallbackRegistrationOutcome(
                RegistrationStatus.Registered, FieldValue(listed, UrlField)?.ToString(), false, null);
    }

    private static CallbackRegistrationOutcome ListNotReturned { get; } = new(
        RegistrationStatus.NotCheckedYet, null, false, "the instance did not return its list of connections");

    private async Task<JsonArray?> ListAsync(
        WhisparrInstance instance, WhisparrBinding binding, CancellationToken ct)
        => await AnsweredAsync(() => instance.ListNotificationsAsync(ct), binding, ct)
            .ConfigureAwait(false) is { } answered
                ? Parsed(answered) as JsonArray
                : null;

    // Null where the instance gave no answer.
    private async Task<WhisparrResponse?> AnsweredAsync(
        Func<Task<WhisparrResponse>> request, WhisparrBinding binding, CancellationToken ct)
    {
        try
        {
            return await request().ConfigureAwait(false);
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            WhisparrSyncLog.MonitoringRequestContained(
                log, WhisparrSyncLog.Classify(failure), binding.BaseAddress.Host);
            return null;
        }
    }

    private static bool IsWebhook(JsonObject entry)
        => WhisparrPayloadReader.Text(entry, "implementation") == WebhookImplementation;

    // A webhook added by hand carries whatever name the person gave it, so an entry is also this
    // extension's when it is a Webhook calling this extension's route.
    private JsonObject? RegistrationIn(JsonArray list)
        => list.OfType<JsonObject>()
                .FirstOrDefault(entry => WhisparrPayloadReader.Text(entry, "name") == RegistrationName)
            ?? list.OfType<JsonObject>().FirstOrDefault(CallsThisRoute);

    private bool CallsThisRoute(JsonObject entry)
        => IsWebhook(entry)
            && FieldValue(entry, UrlField) is JsonValue url
            && url.TryGetValue<string>(out var text)
            && Uri.TryCreate(text, UriKind.Absolute, out var parsed)
            && parsed.AbsolutePath.TrimEnd('/').EndsWith(callbackRoute, StringComparison.OrdinalIgnoreCase);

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

        body[FieldsMember] = FieldsFor(callbackAddress, secret);
        return body;
    }

    // Built from what the instance returned rather than from a fresh object, so fields that build
    // carries and this one does not survive the write. The import triggers are turned on, because an
    // entry without them delivers no import. Every other trigger stays as the person set it.
    private static JsonObject UpdateBody(
        JsonObject listed, string callbackAddress, string secret)
    {
        var body = (JsonObject)listed.DeepClone();
        var replacing = FieldsFor(callbackAddress, secret)
            .OfType<JsonObject>()
            .ToDictionary(field => WhisparrPayloadReader.Text(field, "name")!, field => field, StringComparer.Ordinal);

        if (FieldValue(listed, HeadersField) is JsonArray held && replacing[HeadersField]["value"] is JsonArray sent)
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
        return body;
    }

    private static bool IsNotTheSecret(JsonObject header)
        => !string.Equals(
            WhisparrPayloadReader.Text(header, "key"), SecretHeaderName, StringComparison.OrdinalIgnoreCase);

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
                        ["key"] = SecretHeaderName,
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
        WhisparrResponse? written, string secret, string? storedAddress, string callbackAddress)
    {
        if (written is null)
        {
            return StillHolding(NoAnswer, storedAddress)!;
        }

        var body = Parsed(written);
        return RefusalIn(body)
            ?? StillHolding(ErrorMessageIn(written.StatusCode, body, secret), storedAddress)
            ?? DescribeMismatch(written.StatusCode, storedAddress, callbackAddress);
    }

    // Keyed on the named property and the error code and on nothing else.
    private static string? RefusalIn(JsonNode? body)
    {
        var first = (body as JsonArray)?.OfType<JsonObject>().FirstOrDefault();
        var property = first is null ? null : WhisparrPayloadReader.Text(first, "propertyName");
        var errorCode = first is null ? null : WhisparrPayloadReader.Text(first, "errorCode");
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

        var message = body is JsonObject entry ? WhisparrPayloadReader.Text(entry, "message") : null;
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
    {
        if (storedAddress is null)
        {
            return $"the write answered {writeStatus} and the instance holds no connection under this name";
        }

        return string.Equals(storedAddress, callbackAddress, StringComparison.Ordinal)
            ? $"the write answered {writeStatus} and the instance kept the connection it already had"
            : $"the write answered {writeStatus} and the instance holds '{storedAddress}' under this "
                + $"name rather than '{callbackAddress}'";
    }

    private static int IdOf(JsonObject listed)
        => WhisparrPayloadReader.PositiveId(listed)
            ?? throw new InvalidOperationException(
                "A listed notification carried no id, so there is nothing to update in place.");

    private static JsonNode? FieldValue(JsonObject entry, string name)
        => (entry[FieldsMember] as JsonArray)?
            .OfType<JsonObject>()
            .FirstOrDefault(field => WhisparrPayloadReader.Text(field, "name") == name)?["value"];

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
