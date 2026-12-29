using System.Text.Json;
using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Renamer.Contracts;
using Renamer.Options;

namespace Renamer.Api;

internal static class OptionsEndpoints
{
    private const string OptionsRoute = "/options";

    internal static void Map(IEndpointRouteBuilder routes)
    {
        // extensions.configure and not a media permission: the settings cover every kind, and the automatic
        // rename they can turn on runs as System.
        routes.MapGet(OptionsRoute,
            (OptionsStore options, StoredOptionsConversion conversion, CancellationToken ct)
                => GetOptionsAsync(options, conversion, ct))
            .RequireCovePermission(Permissions.ExtensionsConfigure)
            .RequireCovePermission(Permissions.FilesRead)
            .WithName("RenamerGetOptions")
            .WithSummary("Read the saved rename settings")
            .WithDescription(
                "Returns every member, filling any the stored document omits with its default. An unreadable stored document answers with the defaults and says so rather than failing.");

        // Takes the HttpContext so that a pending conversion is refused before the body is read. .Accepts<>
        // then puts the body in the wire document.
        routes.MapPut(OptionsRoute,
            (HttpContext http, OptionsStore options, StoredOptionsConversion conversion, CancellationToken ct)
                => SaveOptionsAsync(http.Request, options, conversion, ct))
            .Accepts<RenamerOptions>("application/json")
            .RequireCovePermission(Permissions.ExtensionsConfigure)
            .RequireCovePermission(Permissions.FilesRead)
            .WithName("RenamerSaveOptions")
            .WithSummary("Replace the saved rename settings")
            .WithDescription(
                "The body replaces the whole document; a member it omits takes its default. Returns the document as it was stored. Refused with 409 while a one-time conversion of the stored document is still pending.");
    }

    internal static async Task<Ok<OptionsView>> GetOptionsAsync(
        OptionsStore options, StoredOptionsConversion conversion, CancellationToken ct)
    {
        var pending = await conversion.PendingAsync(ct);
        var (saved, bound) = await options.LoadReportedAsync(ct);

        return TypedResults.Ok(new OptionsView(
            saved,
            PendingNameMigration: pending.Names,
            PendingDestinationMigration: pending.Destinations,
            Unreadable: !bound));
    }

    // The stored document is replaced and never merged. Refused while a conversion is pending: an old rule binds
    // to an empty one, so a save would overwrite the only copy of it. That state can outlast a restart.
    internal static async Task<Results<Ok<OptionsView>, BadRequestProblem, ConflictProblem>> SaveOptionsAsync(
        HttpRequest request, OptionsStore options, StoredOptionsConversion conversion, CancellationToken ct)
    {
        var pending = await conversion.PendingAsync(ct);
        if (pending.Names || pending.Destinations)
        {
            return new ConflictProblem("MIGRATION_PENDING", "A one-time conversion of the stored settings has not run yet.");
        }

        RenamerOptions? sent;
        try
        {
            sent = await JsonSerializer.DeserializeAsync<RenamerOptions>(
                request.Body, RenamerOptions.JsonOptions, ct);
        }
        catch (JsonException)
        {
            return new BadRequestProblem("INVALID_OPTIONS", "The request body is not a settings document.");
        }

        if (sent is null)
        {
            return new BadRequestProblem("INVALID_OPTIONS", "The request body is not a settings document.");
        }

        // Repaired first, so that the stored settings are the ones every later load returns.
        var stored = options.Repair(sent);
        await options.SaveAsync(stored, ct);
        return TypedResults.Ok(new OptionsView(
            stored, PendingNameMigration: false, PendingDestinationMigration: false, Unreadable: false));
    }
}
