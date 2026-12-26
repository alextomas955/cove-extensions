using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Unicode;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Import;

/// <summary>The route Whisparr delivers its events to.</summary>
internal static class ImportCallbackEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
        // The one route of this extension that answers a caller holding no Cove permission, declared
        // with the SDK's own convention. An endpoint declaring no convention also admits an anonymous
        // caller, but silently and with a host warning.
        => endpoints.MapPost(CallbackAddress.Route,
            (HttpContext http, IExtensionServiceScopeFactory scopes, ILogger<ImportCore> log,
             CancellationToken ct)
                => DeliverAsync(http, scopes, log, ct))
            .WithName("WhisparrSyncImportCallback")
            .AllowCoveAnonymous();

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
    private static async Task<Results<Ok<ImportAcknowledgement>, BadRequest, UnauthorizedHttpResult>> DeliverAsync(
        HttpContext http,
        IExtensionServiceScopeFactory scopes,
        ILogger log,
        CancellationToken ct)
    {
        var presented = CallbackSecret.PresentedIn(
            http.Request.Headers[WebhookBody.SecretHeaderName],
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
                services.GetRequiredService<OptionsWriter>(),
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

            // The delivery names the scene under the member of the source the instance reads. Null where
            // no connection is configured or the instance did not answer, and the file is then imported
            // without an identifier.
            var reading = WebhookProjector.Read(
                (await services.GetRequiredService<WhisparrTargets>()
                    .ResolveConnectedAsync(ct)
                    .ConfigureAwait(false))?.Source,
                body);

            // Recorded as a refusal rather than an ignore: this product handles the event and could
            // not read the body, which is a different fact from not handling the event.
            if (reading.Candidate is not { } candidate)
            {
                WhisparrSyncLog.ImportUnreadable(log);
                return ImportEventOutcome.Accepted;
            }

            await services.GetRequiredService<ImportCore>()
                .IngestAsync(candidate, ct)
                .ConfigureAwait(false);
            return ImportEventOutcome.Accepted;
        }).ConfigureAwait(false);

        return TypedResults.Ok(new ImportAcknowledgement(outcome));
    }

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

    // Written only onto a connection record that exists: the reading is the page's evidence that an
    // instance is registered and delivering. A null importedAt keeps the last import time.
    private static async Task RecordDeliveryAsync(
        OptionsWriter options,
        CallbackSecretPosition position,
        DateTimeOffset? importedAt,
        CancellationToken ct)
        => await options.MutateAsync(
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
            ct).ConfigureAwait(false);
}
