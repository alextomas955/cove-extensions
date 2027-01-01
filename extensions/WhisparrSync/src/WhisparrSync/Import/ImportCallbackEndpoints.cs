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
using WhisparrSync.Callback;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Import;

internal static class ImportCallbackEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
        // The one route that answers a caller with no Cove permission. Without this convention Cove
        // answers 401.
        => endpoints.MapPost(CallbackAddress.Route, DeliverAsync)
            .WithName("WhisparrSyncImportCallback")
            .Produces(StatusCodes.Status401Unauthorized)
            .AllowCoveAnonymous();

    // Authenticated by the secret this extension minted, in a header or in the address. Whisparr
    // signs no delivery, so on a Cove with sign-in off nothing else protects this route.
    //
    // Runs as System, because the caller is anonymous and Cove would hide the library's videos from
    // the import. The body is read only after the secret matches. The answer does not say whether a
    // file was found, which would let a caller probe the file system.
    private static async Task<Results<Ok<ImportAcknowledgement>, BadRequest, UnauthorizedHttpResult>> DeliverAsync(
        HttpContext http,
        IExtensionServiceScopeFactory scopes,
        RunningWebhookTests tests,
        ILogger<ImportCore> log,
        CancellationToken ct)
    {
        var presented = CallbackSecret.PresentedIn(
            http.Request.Headers[WebhookBody.SecretHeaderName],
            http.Request.Query[CallbackAddress.SecretQueryParameter]);

        if (presented is null
            || !await RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
            {
                var stored = await services.GetRequiredService<CallbackSecretPort>()
                    .ReadAsync(ct)
                    .ConfigureAwait(false);
                return CallbackSecret.Matches(stored, presented.Value);
            }).ConfigureAwait(false))
        {
            return TypedResults.Unauthorized();
        }

        tests.NoteArrived(http.Request.Query[CallbackAddress.TestQueryParameter].ToString());

        if (await ReadBoundedBodyAsync(http.Request, ct).ConfigureAwait(false) is not { } body)
        {
            return TypedResults.BadRequest();
        }

        // Whether an event is acted on does not depend on the source, so this reading also decides
        // whether the delivery is an import. Whisparr's own check of the address arrives as an
        // ignored event.
        var classified = WebhookProjector.Read(null, body);
        if (classified.Outcome == WebhookProjectionOutcome.Unreadable)
        {
            return TypedResults.BadRequest();
        }

        var position = presented.Position;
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

            // Without a Whisparr to work with, a pass imports the file from the history later.
            if (await services.GetRequiredService<WhisparrTargets>()
                .ResolveConnectedAsync(ct)
                .ConfigureAwait(false) is not { } target)
            {
                return ImportEventOutcome.Accepted;
            }

            // The source is null where Whisparr did not answer. The file is then imported without an
            // identifier.
            var reading = WebhookProjector.Read(target.Source, body);

            // A refusal, because this extension handles the event and could not read the body.
            if (reading.Candidate is not { } candidate)
            {
                WhisparrSyncLog.ImportUnreadable(log);
                return ImportEventOutcome.Accepted;
            }

            await services.GetRequiredService<ImportCore>()
                .IngestAsync(candidate with { Instance = target.Binding.Instance }, ct)
                .ConfigureAwait(false);
            return ImportEventOutcome.Accepted;
        }).ConfigureAwait(false);

        return TypedResults.Ok(new ImportAcknowledgement(outcome));
    }

    // Read into a buffer one byte longer than the cap, so a body past the cap is found without
    // reading it whole.
    //
    // Parsed as a node, because the body can have any shape.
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
        // The parser does not look inside string values: an invalid sequence there parses, and then
        // throws when the string is read.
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

    // Cove configures no maximum body size, and the framework's default is far above anything
    // Whisparr sends.
    internal const int MaxCallbackBodyBytes = 64 * 1024;

    // Once per type, because several of the subscribed events come once per file.
    private static void NoteIgnoredEventType(ILogger log, string? eventType)
    {
        if (eventType is null)
        {
            return;
        }

        // The caller chooses this value, so it is shortened, and control characters are replaced so
        // that a line break cannot start a line of its own in Cove's log.
        var shortened = eventType.Length <= EventTypeChars ? eventType : eventType[..EventTypeChars];
        var named = new string([.. shortened.Select(c => char.IsControl(c) ? '?' : c)]);

        if (IgnoredEventTypes.Count >= IgnoredEventTypeCeiling
            || !IgnoredEventTypes.TryAdd(named, true))
        {
            return;
        }

        WhisparrSyncLog.ImportEventTypeIgnored(log, named);
    }

    // Long enough for every event type Whisparr has.
    private const int EventTypeChars = 64;

    // Without a ceiling the caller sets the size of the set. Past it, new types are not reported.
    private const int IgnoredEventTypeCeiling = 64;

    private static readonly ConcurrentDictionary<string, bool> IgnoredEventTypes = new(StringComparer.Ordinal);

    // Written only onto a connection record that exists. A null importedAt keeps the last import
    // time.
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
