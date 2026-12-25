using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Unicode;
using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Options;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapCallbackEndpoints(IEndpointRouteBuilder endpoints)
    {
        // The one route of this extension that answers a caller holding no Cove permission, declared
        // with the SDK's own convention. An endpoint declaring no convention also admits an anonymous
        // caller, but silently and with a host warning.
        endpoints.MapPost(CallbackRoute,
            (HttpContext http, IServiceScopeFactory scopes, CancellationToken ct)
                => CallbackAsync(http, scopes, _log, ct))
            .WithName("WhisparrSyncImportCallback")
            .WithTags(WireTag)
            .AllowCoveAnonymous();

        endpoints.MapPost(CallbackRegisterRoute,
            (RegisterCallbackRequest request, HttpContext http, ICurrentPrincipalAccessor principal,
             CallbackAddressing addressing, CallbackRegistering registering, CancellationToken ct)
                => RegisterCallbackAsync(
                    request, http, principal, Id, addressing, registering, ct))
            .WithName("WhisparrSyncRegisterCallback")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresConnection()
            .DropsSetupReading();

        endpoints.MapGet(CallbackStatusRoute,
            (HttpContext http, ICurrentPrincipalAccessor principal,
             CallbackAddressing addressing, CancellationToken ct)
                => ReadCallbackStatusAsync(http, principal, Id, addressing, ct))
            .WithName("WhisparrSyncGetCallbackStatus")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions);
    }

    // Authenticated by a secret this product minted, the caller being another application rather
    // than a Cove user. Either position is accepted, so a webhook added by hand with the secret in
    // its address still delivers. The instance signs no delivery, so the secret is the whole of the
    // authentication, and on a Cove with its own authentication disabled nothing else stands in
    // front of this route.
    //
    // Runs as System: the caller carries no principal, and Cove's query filters answer an anonymous
    // reader with zero rows and no error, reporting the stored secret as absent and refusing every
    // delivery. The body is read only after the secret matches, so an unauthenticated delivery
    // reaches no allocation, no filesystem probe, no host call and no request to the instance. The answer names no path and does
    // not say whether a file was found, which would make this a filesystem probe.
    internal static async Task<Results<Ok<ImportAcknowledgement>, BadRequest, UnauthorizedHttpResult>> CallbackAsync(
        HttpContext http,
        IServiceScopeFactory scopes,
        ILogger log,
        CancellationToken ct)
    {
        var presented = CallbackSecret.PresentedIn(
            http.Request.Headers[NotificationPort.SecretHeaderName],
            http.Request.Query[CallbackAddress.SecretQueryParameter]);

        var authenticated = presented is not null
            && await RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
            {
                var stored = await services.GetRequiredService<CallbackSecretPort>()
                    .ReadAsync(ct)
                    .ConfigureAwait(false);
                return CallbackSecret.Matches(stored, presented.Value);
            }).ConfigureAwait(false);

        if (!authenticated)
        {
            return TypedResults.Unauthorized();
        }

        if (await ReadBoundedBodyAsync(http.Request, ct).ConfigureAwait(false) is not { } body)
        {
            return TypedResults.BadRequest();
        }

        // A body that names no event is refused before the instance is asked anything. Whether an
        // event is acted on does not depend on the source, so this reading also decides whether the
        // delivery is an import. Whisparr's own check of the address arrives as an ignored event.
        var classified = WebhookProjector.Read(null, body);
        if (classified.Outcome == WebhookProjectionOutcome.Unreadable)
        {
            return TypedResults.BadRequest();
        }

        var position = presented!.Position;
        var outcome = await RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            await RecordDeliveryAsync(
                services.GetRequiredService<OptionsStore>(),
                services.GetRequiredService<OptionsWriteGate>(),
                position,
                classified.Outcome == WebhookProjectionOutcome.Ignored
                    ? null
                    : services.GetRequiredService<TimeProvider>().GetUtcNow(),
                ct).ConfigureAwait(false);

            if (classified.Outcome == WebhookProjectionOutcome.Ignored)
            {
                NoteIgnoredEventType(log, classified.EventType);
                return ImportEventOutcome.Ignored;
            }

            var reading = WebhookProjector.Read(
                await DeliverySourceAsync(services.GetRequiredService<WhisparrAccess>(), ct)
                    .ConfigureAwait(false),
                body);

            // Recorded as a refusal rather than an ignore: this product handles the event and could
            // not read the body, which is a different fact from not handling the event.
            if (reading.Candidate is not { } candidate)
            {
                WhisparrSyncLog.ImportRefused(
                    log,
                    ImportOutcome.RefusedUnreadablePayload,
                    ImportRefusalProjector.NoReportedRoot);
                return ImportEventOutcome.Accepted;
            }

            await services.GetRequiredService<ImportCore>()
                .IngestAsync(candidate, ct)
                .ConfigureAwait(false);
            return ImportEventOutcome.Accepted;
        }).ConfigureAwait(false);

        return TypedResults.Ok(new ImportAcknowledgement(position, outcome));
    }

    // The delivery names the scene under the member of the source the instance reads, so the source
    // is read before the body is. Null where no connection is configured or the instance did not
    // answer, and the file is then imported without an identifier.
    private static async Task<MetadataSource?> DeliverySourceAsync(
        WhisparrAccess whisparr, CancellationToken ct)
        => await OutboundPair.BindingAsync(whisparr.Credentials, ct).ConfigureAwait(false)
            is { } binding
                ? (await whisparr.Sources.ReadAsync(whisparr.Instances, binding, ct)
                    .ConfigureAwait(false)).Source
                : null;

    // Read into a buffer one byte longer than the cap, so a body past the cap is detected without
    // being materialised. A declared length over the cap is refused before the stream is touched.
    //
    // Parsed as a node rather than bound to a record: the body is an anonymous caller's, and a record
    // would assume a shape the caller need not send.
    private static async Task<JsonObject?> ReadBoundedBodyAsync(HttpRequest request, CancellationToken ct)
    {
        if (request.ContentLength is > MaxCallbackBodyBytes)
        {
            return null;
        }

        var buffer = new byte[MaxCallbackBodyBytes + 1];
        var read = await request.Body
            .ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, ct)
            .ConfigureAwait(false);
        // Checked here because the parser does not look inside string values: an invalid sequence
        // there parses, and then throws when the string is read.
        if (read > MaxCallbackBodyBytes || !Utf8.IsValid(buffer.AsSpan(0, read)))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(buffer.AsSpan(0, read)) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // This extension's own bound, not the framework's: Cove configures no maximum request body size,
    // so the framework default applies and is far above anything an instance sends.
    internal const int MaxCallbackBodyBytes = 64 * 1024;

    // Once per distinct type rather than once per delivery: several of the triggers a registration
    // subscribes to fire per file.
    private static void NoteIgnoredEventType(ILogger log, string? eventType)
    {
        if (eventType is null)
        {
            return;
        }

        // Shortened before it reaches the set or the log: the value is caller-chosen, and both the
        // set and a log sink are durable. Control characters are replaced, so a line break cannot
        // start a line of the caller's own in the host's log.
        var shortened = eventType.Length <= EventTypeChars ? eventType : eventType[..EventTypeChars];
        var named = new string([.. shortened.Select(c => char.IsControl(c) ? '?' : c)]);

        if (IgnoredEventTypes.Count >= IgnoredEventTypeCeiling
            || !IgnoredEventTypes.TryAdd(named, true))
        {
            return;
        }

        WhisparrSyncLog.ImportEventTypeIgnored(log, named);
    }

    // Long enough for every event type the instance declares, short enough that no single
    // delivery can write a page of caller-chosen text into the host's log.
    private const int EventTypeChars = 64;

    // Without a ceiling a caller sets the size of the set: the event types the instance declares
    // are a fixed handful, but the string arrives in a request body. Past the ceiling the
    // repeats stop being reported.
    private const int IgnoredEventTypeCeiling = 64;

    // Concurrent: deliveries arrive in parallel and exactly one of them must log.
    private static readonly ConcurrentDictionary<string, bool> IgnoredEventTypes = new(StringComparer.Ordinal);

    // The answer reports what a re-read of the instance's notification list found, not what the write
    // answered. An accepted write says the request was well formed; it does not say the notification
    // points anywhere.
    //
    // An entered address contributes only its scheme, host, port and path prefix, and is the only one
    // tested. With none entered, Whisparr tests each address CallbackCandidates finds. The route and
    // the secret are always this product's own.
    internal static async Task<Results<Ok<CallbackView>, ForbiddenProblem>> RegisterCallbackAsync(
        RegisterCallbackRequest request,
        HttpContext http,
        ICurrentPrincipalAccessor principal,
        string extensionId,
        CallbackAddressing addressing,
        CallbackRegistering registering,
        CancellationToken ct)
    {
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        var (options, secrets, lockdown, clock) = addressing;
        var (gate, credentials, notifications, registrations, machineAddresses) = registering;

        ArgumentNullException.ThrowIfNull(request);

        var edited = CallbackAddress.HostPartOf(request.CallbackAddress, extensionId);
        var stored = await options.LoadAsync(ct).ConfigureAwait(false);

        var secret = await secrets.EnsureAsync(clock.GetUtcNow(), ct).ConfigureAwait(false);
        var host = CallbackAddress.ResolveHost(
            edited.Length > 0 ? edited : stored.CallbackHost, RequestHostOf(http));

        // The address comes from the row that holds the key, so a registration cannot write this
        // product's secret into the instance a save is moving away from. Refused here rather than by
        // handing an empty pair to the port, so an unconfigured connection reaches nothing that
        // could make a request.
        var resolution = await OutboundPair
            .ResolveAsync(credentials, ct).ConfigureAwait(false);
        if (resolution.Binding is not { } binding)
        {
            return TypedResults.Ok(
                ProjectCallback(
                    stored,
                    extensionId,
                    secret,
                    host,
                    null,
                    !lockdown.WouldLockDown()));
        }

        // The found addresses are not tried in place of what was typed: the answer would report on
        // addresses the person did not enter.
        if (edited.Length == 0 && !string.IsNullOrWhiteSpace(request.CallbackAddress))
        {
            return TypedResults.Ok(
                ProjectCallback(
                    stored,
                    extensionId,
                    secret,
                    host,
                    null,
                    !lockdown.WouldLockDown(),
                    [new UnreachedAddress(request.CallbackAddress.Trim(), NotAFullAddress)]));
        }

        IReadOnlyList<string> candidates = edited.Length > 0
            ? [edited]
            : CallbackCandidates.For(
                host, http.Request.Scheme, http.Connection.LocalPort, machineAddresses());

        // Gated, because the port finds this product's notification and then creates or updates it:
        // two registrations overlapping that pair both find none and both create one.
        var outcome = await registrations.RunAsync(
            token => notifications.RegisterAsync(
                binding,
                [.. candidates.Select(candidate => CallbackAddress.WithoutSecret(candidate, extensionId))],
                secret,
                token),
            ct).ConfigureAwait(false);
        // The outcome's tests are in the order the candidates were offered.
        var reached = candidates.Zip(outcome.Tests)
            .FirstOrDefault(pair => pair.Second.Reason is null).First;
        IReadOnlyList<UnreachedAddress> unreached = reached is null
            ? [.. candidates.Zip(outcome.Tests, (candidate, test) => new UnreachedAddress(candidate, test.Reason!))]
            : [];

        // Folded onto the connection the gate reloads, not onto the copy read before the call. The
        // registration is an outbound round trip, the longest window another writer of this record
        // has to commit in, and the secret-position write is one such writer on every delivery.
        // A writer that moved the address in that window leaves the status unwritten: it describes
        // an instance the row no longer names.
        //
        // The host Whisparr reached is stored only once Whisparr holds it, even when it equals the host
        // this request arrived on, so a later request from a different host does not move the
        // address. A refused one is not stored, so the page goes on naming the address Whisparr
        // delivers to.
        var keptHost = outcome.Refusal is null ? reached : null;
        var persisted = await ConnectionTester.FoldCheckingAddressAsync(
            gate,
            options,
            credentials,
            binding.BaseAddress.ToString(),
            (fresh, stillThere) => fresh with
            {
                CallbackHost = keptHost ?? fresh.CallbackHost,
                Connection = stillThere
                    ? (fresh.Connection ?? new WhisparrSyncConnection())
                        with
                    { CallbackRegistration = outcome.Status }
                    : fresh.Connection,
            },
            ct).ConfigureAwait(false);

        return TypedResults.Ok(
            ProjectCallback(
                persisted,
                extensionId,
                secret,
                CallbackAddress.ResolveHost(persisted.CallbackHost, RequestHostOf(http)),
                outcome.Refusal,
                !lockdown.WouldLockDown(),
                unreached));
    }

    internal const string NotAFullAddress = "not a full address with http:// or https:// at the start";

    // The status is the one a registration or a setup check last recorded. This read asks Whisparr
    // nothing.
    //
    // The secret is minted on the first read that needs one, so an address can be shown before any
    // registration exists.
    internal static async Task<Results<Ok<CallbackView>, ForbiddenProblem>> ReadCallbackStatusAsync(
        HttpContext http,
        ICurrentPrincipalAccessor principal,
        string extensionId,
        CallbackAddressing addressing,
        CancellationToken ct)
    {
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        var (options, secrets, lockdown, clock) = addressing;

        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        var secret = await secrets.EnsureAsync(clock.GetUtcNow(), ct).ConfigureAwait(false);

        return TypedResults.Ok(
            ProjectCallback(
                stored,
                extensionId,
                secret,
                CallbackAddress.ResolveHost(stored.CallbackHost, RequestHostOf(http)),
                null,
                !lockdown.WouldLockDown()));
    }

    private static CallbackView ProjectCallback(
        WhisparrSyncOptions stored,
        string extensionId,
        string secret,
        string host,
        string? refusal,
        bool registrationIsSafe,
        IReadOnlyList<UnreachedAddress>? unreached = null)
    {
        var connection = stored.Connection;
        return new CallbackView(
            connection?.CallbackRegistration ?? RegistrationStatus.NotCheckedYet,
            CallbackAddress.WithoutSecret(host, extensionId),
            NotificationPort.SecretHeaderName,
            secret,
            connection?.LastCallbackSecretPosition,
            connection?.LastImportAtUtc,
            refusal,
            registrationIsSafe,
            host,
            unreached ?? []);
    }

    // The host the browser reached Cove at, which Whisparr cannot necessarily reach. That is why the
    // address is editable.
    //
    // Cove runs no forwarded-headers middleware, so behind a reverse proxy the request carries the
    // proxy's hop to Cove: plain http, and no port when the proxy sets Host to $host. The forwarded
    // scheme and host are read here instead. They are trusted only this far: the value is a
    // suggestion shown to the caller, who holds the configure permission and can edit it.
    private static string RequestHostOf(HttpContext http)
    {
        var request = http.Request;
        var forwardedScheme = FirstForwarded(request.Headers["X-Forwarded-Proto"])?.ToLowerInvariant();
        var scheme = forwardedScheme is "http" or "https" ? forwardedScheme : request.Scheme;
        var host = FirstForwarded(request.Headers["X-Forwarded-Host"]) is { } forwardedHost
            && Uri.TryCreate($"{scheme}://{forwardedHost}", UriKind.Absolute, out var parsed)
            && parsed.PathAndQuery == "/"
            && parsed.Fragment.Length == 0
            && parsed.UserInfo.Length == 0
                ? parsed.Authority
                : request.Host.ToString();
        return string.Create(
            CultureInfo.InvariantCulture, $"{scheme}://{host}{request.PathBase}").TrimEnd('/');
    }

    // Each proxy in a chain appends its own value, so the first is what the browser asked for.
    private static string? FirstForwarded(string? header)
        => header?.Split(',')[0].Trim() is { Length: > 0 } first ? first : null;

    // Written only onto a connection record that exists: the reading is the page's evidence that an
    // instance is registered and delivering. A null importedAt keeps the last import time.
    internal static Task RecordDeliveryAsync(
        OptionsStore options,
        OptionsWriteGate gate,
        CallbackSecretPosition position,
        DateTimeOffset? importedAt,
        CancellationToken ct)
    {
        return gate.MutateAsync(
            options,
            stored => stored.Connection is { } connection
                ? stored with
                {
                    Connection = connection with
                    {
                        LastCallbackSecretPosition = position,
                        LastImportAtUtc = importedAt ?? connection.LastImportAtUtc,
                    },
                }
                : stored,
            ct);
    }
}
