using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

/// <summary>What one registration attempt turned out to be, read back off the instance.</summary>
/// <remarks>
/// The status is what the last read of the list found, after a refused write too: a refused update
/// leaves the earlier webhook in place and still delivering. An accepted write says only that the
/// request was well formed, not that the notification now points anywhere.
/// <para>
/// <c>Tests</c> holds the instance's test of each address offered, in the order offered, up to and
/// including the first it reached. When no test passed, nothing was written.
/// </para>
/// </remarks>
internal sealed record WebhookRegistration(
    RegistrationStatus Status, string? StoredAddress, RegistrationRefusal? Refusal = null)
{
    public IReadOnlyList<AddressTest> Tests { get; init; } = [];
}

/// <summary>The instance's test of one callback address.</summary>
/// <remarks><c>Reason</c> is null when the address took the test event.</remarks>
internal sealed record AddressTest(string CallbackAddress, string? Reason);

/// <summary>Registers and reads back this extension's webhook on one Whisparr instance.</summary>
internal sealed class ImportWebhook(ExtensionIdentity extension, ILogger<ImportWebhook> log)
{
    // What a test that got no answer within the transport's bound reports, and a connection the
    // instance found nothing at.
    private const string NoAnswer = "no answer";

    private const string ConnectionRefused = "the connection was refused";

    private const string NoReason = "Whisparr gave no reason";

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
    // The secret travels in a request header the registration sets, never in the address.
    public async Task<WebhookRegistration> RegisterAsync(
        WhisparrInstance instance, IReadOnlyList<string> callbackAddresses, string secret, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);

        if (Parsed(await instance.ReadNotificationSchemaAsync(ct).ConfigureAwait(false))
            is not { IsList: true } kinds)
        {
            return NothingSent(RegistrationRefusalKind.NotSent);
        }

        if (kinds.WebhookOffered is not { } schema)
        {
            return NothingSent(RegistrationRefusalKind.NoWebhookOffered);
        }

        // Without the list, an entry already there would be missed and a second one created.
        if (await ListAsync(instance, ct).ConfigureAwait(false) is not { } list)
        {
            return NothingSent(RegistrationRefusalKind.NotSent);
        }

        var listed = RegistrationIn(list);
        WebhookBody BodyFor(string address)
            => listed is null ? schema.Created(address, secret) : listed.Updated(address, secret);

        var tests = await Task.WhenAll(callbackAddresses.Select(
            address => TestAsync(instance, address, BodyFor(address), secret, ct))).ConfigureAwait(false);
        var reached = Array.FindIndex(tests, test => test.Reason is null);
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

    // Whether the instance holds this extension's registration, as it answers now. An answer that is
    // not a list settles nothing and is not an absent registration: a caller recording this reading
    // would otherwise write "not registered" whenever the key was turned down or the route answered
    // an error, which is the reading a registered instance least deserves.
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

    // Null where the list confirms an accepted write. A refused update leaves the earlier entry, which
    // can hold this same address beside an older secret, so the address alone settles nothing.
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

    private async Task<AddressTest> TestAsync(
        WhisparrInstance instance,
        string callbackAddress,
        WebhookBody body,
        string secret,
        CancellationToken ct)
    {
        var answered = await instance.TestNotificationAsync(body, ct).ConfigureAwait(false);
        var reason = answered switch
        {
            { Outcome: WhisparrOutcome.NoAnswer } => NoAnswer,
            { Taken: true } => null,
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
    private string TestFailureOf(WhisparrAnswer<string> answered, string secret)
    {
        if (Parsed(answered).SaidWithout(secret) is not { } text)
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
