using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Callback;

/// <summary>
/// What one registration came to. The status is what the last read of Whisparr's list found, also
/// after a refused write, because a refused update leaves the earlier webhook delivering.
/// </summary>
/// <remarks>
/// <c>Tests</c> holds why Whisparr did not reach each address, in the order offered, up to and
/// including the first it reached, which is null. When no test passed, nothing was written.
/// </remarks>
internal sealed record WebhookRegistration(
    RegistrationStatus Status, string? StoredAddress, RegistrationRefusal? Refusal = null)
{
    public IReadOnlyList<string?> Tests { get; init; } = [];
}

internal sealed class ImportWebhook(
    ExtensionIdentity extension, RunningWebhookTests running, ILogger<ImportWebhook> log)
{
    private const string NoAnswer = "no answer";

    private const string ConnectionRefused = "the connection was refused";

    private const string AnsweredByAnother = "something other than Cove answered";

    private const string NoReason = "Whisparr gave no reason";

    // The prefixes Whisparr puts before the failure of a webhook test. They name the test, not the
    // failure.
    private static readonly string[] TestFailurePrefixes =
        ["Unable to send test message:", "Unable to post to webhook:"];

    // Long enough for Whisparr's own failure line, short enough to read beside an address.
    private const int ReasonChars = 200;

    // Whisparr tests every address at once, and the webhook is written with the first offered that
    // it reached. At once, because an address it cannot reach can take it longer than one attempt's
    // time limit.
    //
    // The secret travels in a request header the registration sets, never in the address.
    public async Task<WebhookRegistration> RegisterAsync(
        WhisparrInstance instance, IReadOnlyList<string> callbackAddresses, string secret, CancellationToken ct)
    {
        if (Parsed(await instance.ReadNotificationSchemaAsync(ct).ConfigureAwait(false))
            is not { IsList: true } kinds)
        {
            return NothingSent(RegistrationRefusalKind.NotSent);
        }

        if (kinds.WebhookOffered is not { } schema)
        {
            return NothingSent(RegistrationRefusalKind.NoWebhookOffered);
        }

        // Without the list, a webhook already there would be missed and a second one created.
        if (await ListAsync(instance, ct).ConfigureAwait(false) is not { } list)
        {
            return NothingSent(RegistrationRefusalKind.NotSent);
        }

        var listed = RegistrationIn(list);
        WebhookBody BodyFor(string address)
            => listed is null ? schema.Created(address, secret) : listed.Updated(address, secret);

        var tests = await Task.WhenAll(callbackAddresses.Select(
            address => TestAsync(instance, address, BodyFor, secret, ct))).ConfigureAwait(false);
        var reached = Array.IndexOf(tests, null);
        if (reached < 0)
        {
            return Found(listed) with { Tests = tests };
        }

        var sent = callbackAddresses[reached];
        var written = listed is null
            ? await instance.CreateNotificationAsync(BodyFor(sent), ct).ConfigureAwait(false)
            : await instance.UpdateNotificationAsync(listed.Id, BodyFor(sent), ct)
                .ConfigureAwait(false);
        var readBack = await ReadAsync(instance, ct).ConfigureAwait(false);
        return readBack with
        {
            Refusal = RefusalOf(written, readBack, sent, secret),
            Tests = tests[..(reached + 1)],
        };
    }

    // An answer that is not a list settles nothing. A caller that recorded it as not registered
    // would do so whenever the key was turned down.
    public async Task<WebhookRegistration> ReadAsync(WhisparrInstance instance, CancellationToken ct)
        => await ListAsync(instance, ct).ConfigureAwait(false) is { } list
            ? Found(RegistrationIn(list))
            : new WebhookRegistration(RegistrationStatus.NotCheckedYet, null);

    private static WebhookRegistration Found(WebhookBody? listed)
        => listed is null
            ? new WebhookRegistration(RegistrationStatus.NotRegistered, null)
            : new WebhookRegistration(RegistrationStatus.Registered, listed.Address);

    private static WebhookRegistration NothingSent(RegistrationRefusalKind kind)
        => new(RegistrationStatus.NotCheckedYet, null, new RegistrationRefusal(kind, null, false));

    // Null where the list confirms an accepted write. A refused update leaves the earlier entry,
    // which can hold this address beside an older secret, so the address alone settles nothing.
    private RegistrationRefusal? RefusalOf(
        WhisparrAnswer<string> written, WebhookRegistration readBack, string sent, string secret)
    {
        if (written.Taken && string.Equals(readBack.StoredAddress, sent, StringComparison.Ordinal))
        {
            return null;
        }

        if (written.StatusCode is not { } status)
        {
            return new RegistrationRefusal(RegistrationRefusalKind.NotFinished, null, false);
        }

        WhisparrSyncLog.CallbackRegistrationDidNotTake(log, status);
        if (written.Taken)
        {
            return new RegistrationRefusal(
                readBack.Status is RegistrationStatus.NotCheckedYet
                    ? RegistrationRefusalKind.NotConfirmed
                    : RegistrationRefusalKind.NotKept,
                null,
                false);
        }

        var body = Parsed(written);
        return body.SaysTheNameIsInUse
            ? new RegistrationRefusal(RegistrationRefusalKind.NameInUse, null, false)
            : new RegistrationRefusal(
                RegistrationRefusalKind.Refused,
                body.SaidWithout(secret),
                readBack.Status is RegistrationStatus.Registered);
    }

    // Null where the call that Whisparr made arrived here. Whisparr answers its test after that call has
    // ended, so nothing is waited for.
    private async Task<string?> TestAsync(
        WhisparrInstance instance,
        string callbackAddress,
        Func<string, WebhookBody> bodyFor,
        string secret,
        CancellationToken ct)
    {
        var test = running.Start();
        var query = $"?{CallbackAddress.TestQueryParameter}={test}";
        WhisparrAnswer<string> answered;
        bool arrived;
        try
        {
            answered = await instance.TestNotificationAsync(bodyFor(callbackAddress + query), ct)
                .ConfigureAwait(false);
        }
        finally
        {
            arrived = running.End(test);
        }

        var reason = answered switch
        {
            { Outcome: WhisparrOutcome.NoAnswer } => NoAnswer,
            { Taken: true } => arrived ? null : AnsweredByAnother,
            _ => TestFailureOf(answered, secret, query),
        };
        if (reason is not null)
        {
            WhisparrSyncLog.CallbackAddressNotReached(log, callbackAddress, reason);
        }

        return reason;
    }

    // A failed connection answers 500 with the socket's message. An address that answered with an
    // error status answers 400 with the validation failure the test raised, which names the address with
    // its query.
    private string TestFailureOf(WhisparrAnswer<string> answered, string secret, string query)
    {
        if (Parsed(answered).SaidWithout(secret)?.Replace(query, "", StringComparison.Ordinal) is not { } text)
        {
            return NoReason;
        }

        if (text.StartsWith("Connection refused", StringComparison.OrdinalIgnoreCase))
        {
            return ConnectionRefused;
        }

        if (text.StartsWith("Host is unreachable", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("No route to host", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("Network is unreachable", StringComparison.OrdinalIgnoreCase))
        {
            return NoAnswer;
        }

        foreach (var prefix in TestFailurePrefixes)
        {
            if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                text = text[prefix.Length..].TrimStart();
            }
        }

        return text.Length <= ReasonChars ? text : text[..ReasonChars].TrimEnd() + "…";
    }

    private WebhookBody? RegistrationIn(NotificationAnswer list)
        => list.RegistrationFor(CallbackAddress.RouteFor(extension.Id));

    // Null where Whisparr answered no list.
    private async Task<NotificationAnswer?> ListAsync(WhisparrInstance instance, CancellationToken ct)
        => Parsed(await instance.ListNotificationsAsync(ct).ConfigureAwait(false)) is { IsList: true } list
            ? list
            : null;

    private NotificationAnswer Parsed(WhisparrAnswer<string> answered) => NotificationAnswer.Parse(answered, log);
}
