using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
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
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions);

        endpoints.MapGet(CallbackStatusRoute,
            (HttpContext http, ICurrentPrincipalAccessor principal,
             CallbackAddressing addressing, CancellationToken ct)
                => ReadCallbackStatusAsync(http, principal, Id, addressing, ct))
            .WithName("WhisparrSyncGetCallbackStatus")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions);
    }

    // Authenticated by a secret this product minted, the caller being another application rather
    // than a Cove user. Either position is accepted: an address pasted by hand has nowhere but the
    // query to carry one. The instance signs no delivery, so the secret is the whole of the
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
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(scopes);

        var presented = CallbackSecret.PresentedIn(
            http.Request.Headers[CallbackSecret.CustomHeaderName],
            http.Request.Query[CallbackAddress.SecretQueryParameter]);

        var authenticated = presented is not null
            && await RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
            {
                var stored = await services.GetRequiredService<ICallbackSecretPort>()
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

        // A body that names no event is refused before the instance is asked anything.
        if (WebhookProjector.Read(null, body).Outcome == WebhookProjectionOutcome.Unreadable)
        {
            return TypedResults.BadRequest();
        }

        var position = presented!.Position;
        var outcome = await RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            await RecordSecretPositionAsync(
                services.GetRequiredService<OptionsStore>(),
                services.GetRequiredService<OptionsWriteGate>(),
                position,
                ct).ConfigureAwait(false);

            var reading = WebhookProjector.Read(
                await DeliverySourceAsync(services.GetRequiredService<WhisparrAccess>(), ct)
                    .ConfigureAwait(false),
                body);
            if (reading.Outcome == WebhookProjectionOutcome.Ignored)
            {
                NoteIgnoredEventType(log, reading.EventType);
                return ImportEventOutcome.Ignored;
            }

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

            await services.GetRequiredService<IImportCore>()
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
                ? await whisparr.Sources.ReadAsync(whisparr.Instances, binding, ct)
                    .ConfigureAwait(false)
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
        if (read > MaxCallbackBodyBytes)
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
        // set and a log sink are durable.
        var named = eventType.Length <= EventTypeChars ? eventType : eventType[..EventTypeChars];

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
    // An edited address contributes only its scheme, host, port and path prefix. The route and the
    // secret are always this product's own.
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

        ArgumentNullException.ThrowIfNull(addressing);
        ArgumentNullException.ThrowIfNull(registering);
        var (options, secrets, lockdown, clock) = addressing;
        var (gate, credentials, notifications, registrations) = registering;

        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(gate);
        ArgumentNullException.ThrowIfNull(notifications);
        ArgumentNullException.ThrowIfNull(registrations);
        ArgumentNullException.ThrowIfNull(lockdown);

        // Stored even when it equals the host this request arrived on. What storing it buys is that a
        // later request from a different host does not move the address.
        var edited = CallbackAddress.HostPartOf(request.CallbackAddress, extensionId);
        var stored = edited.Length > 0
            ? await gate.MutateAsync(options, current => current with { CallbackHost = edited }, ct)
                .ConfigureAwait(false)
            : await options.LoadAsync(ct).ConfigureAwait(false);

        var secret = await secrets.EnsureAsync(clock.GetUtcNow(), ct).ConfigureAwait(false);
        var host = CallbackAddress.ResolveHost(stored.CallbackHost, RequestHostOf(http));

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
                    resolution.Missing,
                    null,
                    !await lockdown.WouldLockDownAsync(ct).ConfigureAwait(false)));
        }

        // Gated, because the port finds this product's notification and then creates or updates it:
        // two registrations overlapping that pair both find none and both create one.
        var outcome = await registrations.RunAsync(
            token => notifications.RegisterAsync(
                binding,
                CallbackAddress.WithoutSecret(host, extensionId),
                secret,
                token),
            ct).ConfigureAwait(false);

        // Folded onto the connection the gate reloads, not onto the copy read before the call. The
        // registration is an outbound round trip, the longest window another writer of this record
        // has to commit in, and the secret-position write is one such writer on every delivery.
        // A writer that moved the address in that window leaves the status unwritten: it describes
        // an instance the row no longer names.
        var stillThere = false;
        var persisted = await gate.MutateAfterAsync(
            options,
            async (_, readCt) =>
            {
                var held = await credentials
                    .ReadConnectionAsync(readCt).ConfigureAwait(false);
                stillThere = ConnectionTester.IsSameAddress(
                    held?.Address, binding.BaseAddress.ToString());
            },
            fresh => stillThere
                ? fresh with
                {
                    Connection = (fresh.Connection ?? new WhisparrSyncConnection())
                        with
                    { CallbackRegistration = outcome.Status },
                }
                : fresh,
            ct).ConfigureAwait(false);

        return TypedResults.Ok(
            ProjectCallback(
                persisted,
                extensionId,
                secret,
                host,
                null,
                outcome.Refusal,
                !await lockdown.WouldLockDownAsync(ct).ConfigureAwait(false)));
    }

    // The status is the one a registration attempt recorded, and is not re-derived
    // by contacting Whisparr: opening the page would then make an outbound request whose failure is
    // indistinguishable from an absent registration.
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

        ArgumentNullException.ThrowIfNull(addressing);
        var (options, secrets, lockdown, clock) = addressing;

        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(secrets);
        ArgumentNullException.ThrowIfNull(lockdown);
        ArgumentNullException.ThrowIfNull(clock);

        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        var secret = await secrets.EnsureAsync(clock.GetUtcNow(), ct).ConfigureAwait(false);

        return TypedResults.Ok(
            ProjectCallback(
                stored,
                extensionId,
                secret,
                CallbackAddress.ResolveHost(stored.CallbackHost, RequestHostOf(http)),
                null,
                null,
                !await lockdown.WouldLockDownAsync(ct).ConfigureAwait(false)));
    }

    private static CallbackView ProjectCallback(
        WhisparrSyncOptions stored,
        string extensionId,
        string secret,
        string host,
        ConnectionSetting? missing,
        string? refusal,
        bool registrationIsSafe)
    {
        var connection = stored.Connection;
        return new CallbackView(
            connection?.CallbackRegistration ?? RegistrationStatus.NotCheckedYet,
            CallbackAddress.WithSecret(host, extensionId, secret),
            CallbackAddress.WithoutSecret(host, extensionId),
            connection?.LastCallbackSecretPosition,
            missing,
            refusal,
            registrationIsSafe);
    }

    // The host the browser reached Cove at, which Whisparr cannot necessarily reach. That is why the
    // address is editable.
    private static string RequestHostOf(HttpContext http)
        => string.Create(
            CultureInfo.InvariantCulture,
            $"{http.Request.Scheme}://{http.Request.Host}{http.Request.PathBase}").TrimEnd('/');

    // Written only onto a connection record that exists: the reading is the page's evidence that an
    // instance is registered and delivering.
    internal static Task RecordSecretPositionAsync(
        OptionsStore options,
        OptionsWriteGate gate,
        CallbackSecretPosition position,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(gate);

        return gate.MutateAsync(
            options,
            stored => stored.Connection is { } connection
                ? stored with { Connection = connection with { LastCallbackSecretPosition = position } }
                : stored,
            ct);
    }
}
