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

namespace Renamer.Api;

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
            .RequireCovePermission(Permissions.FilesRead)
            .WithName("RenamerPreview")
            .WithSummary("Preview the rename of a named selection")
            .WithDescription(
                "Plans every file of the given entities against the saved settings and returns the planned move for each, plus the totals a confirmation needs. Touches no disk.");

        // Takes the HttpContext because typed binding refuses an empty body, which here means the defaults.
        // .Accepts<> then puts the body in the wire document.
        routes.MapPost(PreviewSampleRoute,
            (HttpContext http, OptionsStore store, CancellationToken ct)
                => PreviewSampleAsync(http.Request, store, ct))
            // Without isOptional the generated client would demand a body.
            .Accepts<PreviewSampleRequest>(isOptional: true, "application/json")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.AnyRead)
            .WithName("RenamerPreviewSample")
            .WithSummary("Preview sample names for unsaved settings")
            .WithDescription(
                "Renders the sample set against settings that have not been saved, which is what the settings page shows as the user types. An empty body, or one naming no settings, previews the defaults rather than what is stored.");
    }

    internal static async Task<Results<Ok<PreviewResponse>, BadRequestProblem, ForbiddenProblem>> PreviewAsync(
        RenamerRequest req, ICurrentPrincipalAccessor principal, IRenamerDataPort port, RenamerPlanner planner,
        OptionsStore options, ILogger<RouteLookups> log, CancellationToken ct)
    {
        if (!RouteInput.TryParseKind(req.EntityType, out var kind))
        {
            return RouteInput.UnsupportedEntityType();
        }

        var (readPermission, _) = EntityAccessGuard.PermissionsFor(kind);
        if (RoutePermissions.Forbidden(principal, readPermission) is { } denied)
        {
            return denied;
        }

        if (RouteInput.RefusedEntityIds(req.EntityIds) is { } refused)
        {
            return refused;
        }

        var saved = await options.LoadAsync(ct);

        // The same steps as a real run, so that the preview shows what it will do.
        var lookups = RouteLookups.From(saved, log);
        var loaded = await port.LoadEntitiesAsync(kind, req.EntityIds, ct);
        var byId = loaded.ToDictionary(e => e.EntityId);

        var claimedTargets = new Dictionary<string, string>(PathOps.PathComparer);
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

        // Both use one path limit, so that the total agrees with the rows.
        var summary = BatchPreview.Summarize(items, sizeByFileId, saved.FullPathMax);

        return TypedResults.Ok(
            new PreviewResponse(
                [.. items.Select(i => PreviewItemView.From(
                    i, BatchPreview.InFlightPathOverflows(i, saved.FullPathMax)))],
                summary));
    }

    internal static async Task<Results<Ok<IReadOnlyList<PreviewSampleResult>>, BadRequestProblem>> PreviewSampleAsync(
        HttpRequest httpReq, OptionsStore store, CancellationToken ct)
    {
        // A string, to tell an empty body from a malformed one.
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

            options = req?.Options;
        }

        options = options is null ? new RenamerOptions() : store.Repair(options);

        var results = SampleItems.All
            .Select(sample => RenderSample(sample, options))
            .ToList();

        return TypedResults.Ok<IReadOnlyList<PreviewSampleResult>>(results);
    }

    private static PreviewSampleResult RenderSample(RenamerEntity sample, RenamerOptions settings)
    {
        var options = settings with
        {
            FolderTemplate = settings.KindDestination(sample.Kind)?.Template ?? settings.FolderTemplate,
            Performers = WithoutIdRules(settings.Performers),
            Tags = WithoutIdRules(settings.Tags),
        };

        var file = sample.Files[0];
        var tokens = MetadataProjector.Project(sample, file, options);
        var (result, dropped) = TemplateEngine.RenderWithDropped(
            tokens, sample.Performers, sample.TagRefs, options);

        var flags = new List<PreviewSampleWarning>();

        if (result.Filename.Length == 0)
        {
            flags.Add(PreviewSampleWarning.Empty);
        }

        if (TemplateEngine.WouldSanitizeFilename(tokens, sample.Performers, sample.TagRefs, options))
        {
            flags.Add(PreviewSampleWarning.Sanitized);
        }

        if (dropped.Count > 0)
        {
            flags.Add(PreviewSampleWarning.LengthReduced);
        }

        bool gated = options.RequiredFields.Any(field =>
            TemplateEngine.ResolveField(tokens, sample.Performers, sample.TagRefs, options, field).Length == 0);
        if (gated)
        {
            flags.Add(PreviewSampleWarning.GatingSkip);
        }

        string newName = result.Filename + result.Ext;

        return new PreviewSampleResult(
            SampleLabel: sample.Kind.ToString(),
            OldName: file.Basename,
            NewName: newName,
            Folder: result.FolderPath,
            Flags: flags.ToArray(),
            DroppedFields: dropped.ToArray());
    }

    // These rules name the user's own performers and tags. The ids of the samples are made up, so a match would
    // be by chance.
    private static MultiValueOptions WithoutIdRules(MultiValueOptions options)
        => options with { WhitelistIds = [], BlacklistIds = [] };
}
