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
using static Cove.Extensions.Shared.MinimalApiPermissions;

namespace Renamer.Api;

/// <summary>The saved settings, and what the settings page needs beside them.</summary>
internal static class OptionsEndpoints
{
    private const string OptionsRoute = "/options";

    internal static void Map(IEndpointRouteBuilder routes)
    {
        // Gated on extensions.configure, not on a media permission: one settings document decides how
        // every kind is named and where it is moved, and the auto-rename it can switch on runs later as
        // System. Holding write over one kind is not consent to reconfigure the extension. This is the
        // permission Cove's own extension-data routes carry, which is where these settings lived.
        routes.MapGet(OptionsRoute,
            (ICurrentPrincipalAccessor principal, OptionsStore options, StoredOptionsConversion conversion,
                CancellationToken ct)
                => GetOptionsAsync(principal, options, conversion, ct))
            .RequireCovePermission(Permissions.ExtensionsConfigure)
            .WithName("RenamerGetOptions")
            .WithSummary("Read the saved rename settings")
            .WithDescription(
                "Returns every member, filling any the stored document omits with its default. An unreadable stored document answers with the defaults and says so rather than failing.");

        // Binds the raw HttpContext so the pending-conversion refusal comes before the body is read and
        // a malformed body is this route's own 400. .Accepts<> is what puts the request schema in the
        // document.
        routes.MapPut(OptionsRoute,
            (HttpContext http, ICurrentPrincipalAccessor principal, OptionsStore options,
                StoredOptionsConversion conversion, CancellationToken ct)
                => SaveOptionsAsync(http.Request, principal, options, conversion, ct))
            .Accepts<RenamerOptions>("application/json")
            .RequireCovePermission(Permissions.ExtensionsConfigure)
            .WithName("RenamerSaveOptions")
            .WithSummary("Replace the saved rename settings")
            .WithDescription(
                "The body replaces the whole document; a member it omits takes its default. Returns the document as it was stored. Refused with 409 while a one-time conversion of the stored document is still pending.");
    }

    internal static async Task<Results<Ok<OptionsView>, ForbiddenProblem>> GetOptionsAsync(
        ICurrentPrincipalAccessor principal, OptionsStore options, StoredOptionsConversion conversion,
        CancellationToken ct)
    {
        if (Forbidden(principal, Permissions.ExtensionsConfigure) is { } denied)
        {
            return denied;
        }

        var pending = await conversion.PendingAsync(ct);
        var (saved, bound) = await options.LoadReportedAsync(ct);

        return TypedResults.Ok(new OptionsView(
            saved,
            PendingNameMigration: pending.Names,
            PendingDestinationMigration: pending.Destinations,
            Unreadable: !bound));
    }

    // Persists the settings, in the spelling the store owns rather than the wire's.
    //
    // The stored document is replaced, not merged: what goes back is the members RenamerOptions
    // declares. A property only a newer version knows about is readable here, because a load ignores
    // what it does not recognize, but it does not survive this write.
    //
    // Refused while the stored blob still holds a shape the one-time conversion has not resolved: the
    // model binds a name-keyed rule to nothing and a bare destination path to the destination that moves
    // nothing, so a save would write those blanks over the only copy of the user's rules. The conversion
    // defers until Cove has supplied the entity rows or library paths it needs, so this state outlives
    // a restart and is not a race.
    internal static async Task<Results<Ok<OptionsView>, BadRequestProblem, ConflictProblem, ForbiddenProblem>> SaveOptionsAsync(
        HttpRequest request, ICurrentPrincipalAccessor principal, OptionsStore options,
        StoredOptionsConversion conversion, CancellationToken ct)
    {
        if (Forbidden(principal, Permissions.ExtensionsConfigure) is { } denied)
        {
            return denied;
        }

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

        // Repaired before the write, so the stored blob holds what every later load would answer and a
        // null list or a zero length cap never reaches the store.
        var stored = options.Repair(sent);
        await options.SaveAsync(stored, ct);
        return TypedResults.Ok(new OptionsView(
            stored, PendingNameMigration: false, PendingDestinationMigration: false, Unreadable: false));
    }
}
