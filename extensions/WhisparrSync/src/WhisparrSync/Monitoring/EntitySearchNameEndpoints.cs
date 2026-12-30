using System.Text;
using Cove.Core.Auth;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Setup;

namespace WhisparrSync.Monitoring;

internal static class EntitySearchNameEndpoints
{
    // Whisparr has no limit of its own.
    private const int LongestName = 200;

    internal static void Map(IEndpointRouteBuilder endpoints)
        => endpoints.MapPost("/entity/{kind}/{coveId}/search-name", ChangeAsync)
            .WithName("WhisparrSyncSetStudioSearchName")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Use)
            .RequiresSetup();

    // The name is read back, because Whisparr's answer does not show that it took the change. A later
    // save can still undo it: Whisparr saves a studio once more after each write, from the copy that
    // the write made, and a scene list read saves the copy it took at its start. Whisparr shows
    // neither save, only that a scene list read runs, so no check here can rule it out.
    //
    // The change does not get the caller's token: the next change of the studio would start while
    // Whisparr still works on this one.
    private static async Task<Results<Ok<SearchNameChangeResult>, BadRequest>> ChangeAsync(
        [AsParameters] EntityRoute route,
        SearchNameChangeRequest request,
        WhisparrTargets targets,
        HeldEntityReader entities,
        StudioChanges changes,
        CancellationToken ct)
    {
        var name = request.SearchName?.Trim() ?? "";
        if (!RouteInput.TryReadEntity(route, out var kind)
            || kind is not WhisparrEntityKind.Studio
            || !IsSearchable(name))
        {
            return TypedResults.BadRequest();
        }

        var refusal = await targets.ResolveAsync(ct).ConfigureAwait(false) is { } target
            ? await changes.RunAsync(kind, token => SetAsync(target, token), CancellationToken.None).ConfigureAwait(false)
            : RefusalKind.NotConfigured;
        return TypedResults.Ok(new SearchNameChangeResult(refusal));

        async Task<Refusal> SetAsync(WhisparrTarget target, CancellationToken changeCt)
        {
            var reading = await entities.ReadAsync(kind, route.CoveId, target, changeCt).ConfigureAwait(false);
            if (reading.Value is not { } held)
            {
                return reading.Refusal;
            }

            if (held.State.SearchName == name)
            {
                return RefusalKind.None;
            }

            var sent = target.Counted(await target.Instance
                .SetStudioSearchNameAsync(held.ForeignId, held.EntityId, name, changeCt)
                .ConfigureAwait(false));
            if (!sent.Taken)
            {
                return Refusal.OfWrite(sent);
            }

            var after = await entities.ReadAsync(kind, route.CoveId, target, changeCt).ConfigureAwait(false);
            return after.Value?.State.SearchName == name
                ? RefusalKind.None
                : RefusalKind.InstanceDidNotReportTheChange;
        }
    }

    // Whisparr compares names by their letters and digits alone, so a name with neither names no
    // studio.
    private static bool IsSearchable(string name)
        => name.Length == 0
            || (name.Length <= LongestName
                && !name.Any(char.IsControl)
                && name.EnumerateRunes().Any(Rune.IsLetterOrDigit));
}
