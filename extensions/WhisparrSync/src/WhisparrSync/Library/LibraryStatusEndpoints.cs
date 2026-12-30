using System.Diagnostics;
using Cove.Core.Auth;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;

namespace WhisparrSync.Library;

internal static class LibraryStatusEndpoints
{
    // One page, as Cove's list pages default perPage.
    private const int MaxLibraryStatusIds = 40;

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/library/{kind}/status", ReadLibraryStatusAsync)
            .WithName("WhisparrSyncGetLibraryStatus")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);
    }

    private static async Task<Results<Ok<LibraryStatusView>, BadRequest>>
        ReadLibraryStatusAsync(
            string kind,
            LibraryStatusRequest request,
            WhisparrTargets targets,
            LibraryStatusPort cards,
            EntityIdentityPort identities,
            CancellationToken ct)
    {
        if (!RouteInput.TryReadKind<LibraryCardKind>(kind, out var card)
            || request is not { CoveIds.Count: > 0 }
            || request.CoveIds.Any(coveId => coveId < 1))
        {
            return TypedResults.BadRequest();
        }

        var asked = request.CoveIds.Count > MaxLibraryStatusIds
            ? request.CoveIds.Take(MaxLibraryStatusIds).ToArray()
            : request.CoveIds;

        if (await targets.ResolveAsync(ct).ConfigureAwait(false) is not { } target)
        {
            return TypedResults.Ok(
                new LibraryStatusView(card, [], LibraryStatusRefusalKind.NoInstanceConnected));
        }

        if (target.Source is not { } source)
        {
            return TypedResults.Ok(
                new LibraryStatusView(card, [], LibraryStatusPort.RefusalOf(target.SourceRead)));
        }

        var answered = card == LibraryCardKind.Video
            ? await ReadVideoCardsAsync(cards, identities, target, source, asked, ct)
                .ConfigureAwait(false)
            : await cards
                .ReadEntityCardsAsync(
                    target.Instance,
                    EntityKindOf(card),
                    source,
                    asked,
                    ct)
                .ConfigureAwait(false);

        return TypedResults.Ok(
            new LibraryStatusView(
                card,
                answered.Rows,
                RefusalOver(answered.Rows, answered.Dropped),
                asked.Count != request.CoveIds.Count,
                source));
    }

    private static async Task<(IReadOnlyList<LibraryStatusRow> Rows, LibraryStatusRefusalKind Dropped)>
        ReadVideoCardsAsync(
            LibraryStatusPort cards,
            EntityIdentityPort identities,
            WhisparrTarget target,
            MetadataSource source,
            IReadOnlyList<int> coveIds,
            CancellationToken ct)
    {
        var movies = await cards.ReadMovieCardsAsync(target.Instance, coveIds, ct).ConfigureAwait(false);
        var identified = await identities
            .ResolveScenesAsync([.. coveIds.Where(coveId => !movies.Readings.ContainsKey(coveId))], source, ct)
            .ConfigureAwait(false);

        var answered = await LibraryStatusPort.ReadSceneCardsAsync(target.Instance, identified, ct)
            .ConfigureAwait(false);

        return (
            [.. coveIds.Select(coveId => new LibraryStatusRow(
                coveId,
                movies.Readings.GetValueOrDefault(coveId) ?? answered.Readings.GetValueOrDefault(coveId)))],
            answered.Dropped is LibraryStatusRefusalKind.None ? movies.Dropped : answered.Dropped);
    }

    // A reason for the whole page needs both: a read of Whisparr gave no usable answer, and no card
    // established whether Whisparr holds it. Otherwise each card shows its own by drawing no badge.
    // An excluded card comes off the exclusion list, which says nothing about whether the batch
    // answered, so it counts as not established.
    private static LibraryStatusRefusalKind RefusalOver(
        IReadOnlyList<LibraryStatusRow> rows, LibraryStatusRefusalKind dropped)
    {
        var asked = rows.Count(row => row.Reading is not null);
        var unestablished = rows.Count(row => row.Reading is
        {
            State: WhisparrEntityState.StatusUnknown or WhisparrEntityState.Excluded,
        });

        return asked == unestablished ? dropped : LibraryStatusRefusalKind.None;
    }

    private static WhisparrEntityKind EntityKindOf(LibraryCardKind card)
        => card switch
        {
            LibraryCardKind.Studio => WhisparrEntityKind.Studio,
            LibraryCardKind.Performer => WhisparrEntityKind.Performer,
            LibraryCardKind.Video => throw new ArgumentException("A video card names no entity.", nameof(card)),
            _ => throw new UnreachableException(),
        };
}
