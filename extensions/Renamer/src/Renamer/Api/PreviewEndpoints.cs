using System.Text.Json;
using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Renamer.Contracts;
using Renamer.Engine;
using Renamer.Options;
using Renamer.Planner;
using static Cove.Extensions.Shared.MinimalApiPermissions;

namespace Renamer.Api;

/// <summary>The dry run of a selection, and the sample names the settings page shows.</summary>
internal static class PreviewEndpoints
{
    private const string PreviewRoute = "/preview";
    private const string PreviewSampleRoute = "/preview-sample";

    internal static void Map(IEndpointRouteBuilder routes)
    {
        routes.MapPost(PreviewRoute,
            (RenamerRequest req, ICurrentPrincipalAccessor principal, IRenamerDataPort port, RenamerPlanner planner,
                OptionsStore options, ILogger<RouteLookups> log, CancellationToken ct)
                => PreviewAsync(req, principal, port, planner, options, log, ct))
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.AnyRead)
            .WithName("RenamerPreview")
            .WithSummary("Preview the rename of a named selection")
            .WithDescription(
                "Plans every file of the given entities against the saved settings and returns the planned move for each, plus the totals a confirmation needs. Touches no disk.");

        // The handler reads the raw request so an empty body means the defaults, which typed binding
        // cannot express. No parameter declares the body, so .Accepts<> is what puts its schema in the
        // emitted document and under its drift check.
        routes.MapPost(PreviewSampleRoute,
            (HttpContext http, ICurrentPrincipalAccessor principal, OptionsStore store, CancellationToken ct)
                => PreviewSampleAsync(http.Request, principal, store, ct))
            // isOptional, because the handler reads the raw body and treats an absent one as the
            // defaults. The overload without it declares the body required, which would tell a
            // generated client the defaults cannot be asked for without sending a dummy object.
            .Accepts<PreviewSampleRequest>(isOptional: true, "application/json")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.AnyRead)
            .WithName("RenamerPreviewSample")
            .WithSummary("Preview sample names for unsaved settings")
            .WithDescription(
                "Renders the sample set against settings that have not been saved, which is what the settings page shows as the user types. An empty body, or one naming no settings, previews the defaults rather than what is stored.");
    }

    // The synchronous dry run: plans each requested id and mutates nothing.
    internal static async Task<Results<Ok<PreviewResponse>, BadRequestProblem, ForbiddenProblem>> PreviewAsync(
        RenamerRequest req, ICurrentPrincipalAccessor principal, IRenamerDataPort port, RenamerPlanner planner,
        OptionsStore options, ILogger<RouteLookups> log, CancellationToken ct)
    {
        // The kind is resolved first so the check gates on that kind's read permission. An unparseable
        // kind is a 400 before the check; it carries no ids and reads no data.
        if (!RouteInput.TryParseKind(req.EntityType, out var kind))
        {
            return RouteInput.UnsupportedEntityType();
        }

        var (readPermission, _) = EntityAccessGuard.PermissionsFor(kind);
        if (Forbidden(principal, readPermission) is { } denied)
        {
            return denied;
        }

        if (RouteInput.RefusedEntityIds(req.EntityIds) is { } refused)
        {
            return refused;
        }

        var saved = await options.LoadAsync(ct);

        // The batch's own lookups and loader, so the preview plans exactly what a run would. The walk
        // follows the caller's id order; an id the load did not return contributes nothing.
        var lookups = RouteLookups.From(saved, log);
        var loaded = await port.LoadEntitiesAsync(kind, req.EntityIds, ct);
        var byId = loaded.ToDictionary(e => e.EntityId);

        var claimedTargets = new HashSet<string>(PathOps.PathComparer);
        var items = new List<RenamerPlanItem>();
        var sizeByFileId = new Dictionary<int, long>();
        foreach (var id in req.EntityIds)
        {
            ct.ThrowIfCancellationRequested();
            if (!byId.TryGetValue(id, out var entity))
            {
                continue;
            }

            var plan = await planner.PlanLoadedEntity(entity, saved, lookups, ct, claimedTargets);
            items.AddRange(plan.Items);
            foreach (var file in entity.Files)
            {
                sizeByFileId[file.FileId] = file.SizeBytes;
            }
        }

        // The path budget is read from the loaded options once and handed to both halves of the
        // response below, so the aggregate's in-flight overflow count and the per-item flags cannot be
        // measured against different limits and disagree.
        var summary = BatchPreview.Summarize(items, sizeByFileId, saved.FullPathMax);

        return TypedResults.Ok(
            new PreviewResponse(
                [.. items.Select(i => PreviewItemView.From(
                    i, BatchPreview.InFlightPathOverflows(i, saved.FullPathMax)))],
                summary));
    }

    // Runs the template engine over fixed samples with the in-flight options from the request body.
    // Selection-less and pure: no planner, no database, no disk, so a hostile template cannot escape
    // or amplify. The permission is enforced before any body read or engine work. An empty or
    // null-options body takes the defaults; malformed JSON is a 400.
    internal static async Task<Results<Ok<IReadOnlyList<PreviewSampleResult>>, BadRequestProblem, ForbiddenProblem>> PreviewSampleAsync(
        HttpRequest httpReq, ICurrentPrincipalAccessor principal, OptionsStore store, CancellationToken ct)
    {
        // The samples are fixed and touch no library data, so any kind's read permission admits them.
        if (!RoutePermissions.HasAnyRead(principal))
        {
            return new ForbiddenProblem();
        }

        // Read to a string first to tell "no content", which takes the defaults, from "content
        // present but malformed", which is a 400. System.Text.Json throws on a zero-length stream.
        string body;
        using (var reader = new StreamReader(httpReq.Body, leaveOpen: true))
        {
            body = await reader.ReadToEndAsync(ct);
        }

        RenamerOptions? options;
        if (string.IsNullOrWhiteSpace(body))
        {
            options = null;
        }
        else
        {
            PreviewSampleRequest? req;
            try
            {
                req = JsonSerializer.Deserialize<PreviewSampleRequest>(body, RenamerOptions.JsonOptions);
            }
            catch (JsonException)
            {
                return new BadRequestProblem("INVALID_BODY", "The request body could not be read.");
            }

            // A body carrying no Options takes the defaults too.
            options = req?.Options;
        }

        options = options is null ? new RenamerOptions() : store.Repair(options);

        var results = SampleTokenSets.All
            .Select(sample => RenderSample(sample, options))
            .ToList();

        return TypedResults.Ok<IReadOnlyList<PreviewSampleResult>>(results);
    }

    // The dropped field names come from the engine, never a string diff.
    private static PreviewSampleResult RenderSample(SampleTokenSets.Sample sample, RenamerOptions options)
    {
        var (result, dropped) = TemplateEngine.RenderWithDropped(
            sample.Tokens, sample.MultiValues, options);

        var flags = new List<PreviewSampleWarning>();

        if (result.Filename.Length == 0)
        {
            flags.Add(PreviewSampleWarning.Empty);
        }

        if (TemplateEngine.WouldSanitizeFilename(sample.Tokens, sample.MultiValues, options))
        {
            flags.Add(PreviewSampleWarning.Sanitized);
        }

        if (dropped.Count > 0)
        {
            flags.Add(PreviewSampleWarning.LengthReduced);
        }

        bool gated = options.RequiredFields.Any(field =>
            TemplateEngine.ResolveField(sample.Tokens, sample.MultiValues, options, field).Length == 0);
        if (gated)
        {
            flags.Add(PreviewSampleWarning.GatingSkip);
        }

        string newName = result.Filename + result.Ext;

        return new PreviewSampleResult(
            SampleLabel: sample.Label,
            OldName: sample.OldName,
            NewName: newName,
            Folder: result.FolderPath,
            Flags: flags.ToArray(),
            DroppedFields: dropped.ToArray());
    }
}
