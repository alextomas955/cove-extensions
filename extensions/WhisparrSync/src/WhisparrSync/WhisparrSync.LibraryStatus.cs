using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Library;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapLibraryStatusEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(LibraryStatusRoute,
            (string kind, LibraryStatusRequest request, ICurrentPrincipalAccessor principal,
             WhisparrAccess whisparr,
             LibraryStatusPort cards, ILibraryCardIdentityPort sceneCards, CancellationToken ct)
                => ReadLibraryStatusAsync(
                    kind, request, principal, whisparr, cards, sceneCards, ct))
            .WithName("WhisparrSyncGetLibraryStatus")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ReadPermissions);
    }

    // One row per requested identifier, in the order requested. The row count is the caller's and
    // never the library's.
    internal static async Task<Results<Ok<LibraryStatusView>, BadRequest, ForbiddenProblem>>
        ReadLibraryStatusAsync(
            string kind,
            LibraryStatusRequest request,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            LibraryStatusPort cards,
            ILibraryCardIdentityPort sceneCards,
            CancellationToken ct)
    {
        if (!HasReadPermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (!TryReadCardKind(kind, out var card)
            || request is not { CoveIds.Count: > 0 }
            || request.CoveIds.Any(coveId => coveId < 1))
        {
            return TypedResults.BadRequest();
        }

        // Bounded to one rendered page, the same figure Cove's list pages default perPage to. A
        // longer body is answered as far as the page reaches, and the response says it was trimmed.
        var asked = request.CoveIds.Count > MissingPerPage
            ? request.CoveIds.Take(MissingPerPage).ToArray()
            : request.CoveIds;

        if (await ResolveTargetAsync(whisparr, ct).ConfigureAwait(false)
            is not { } target)
        {
            return TypedResults.Ok(
                new LibraryStatusView(card, [], LibraryStatusRefusalKind.NoInstanceConnected));
        }

        // The identities a card is asked about are read in the instance's own source, so with no
        // source read nothing could be asked.
        if (target.Source is not { } source)
        {
            return TypedResults.Ok(
                new LibraryStatusView(
                    card,
                    [],
                    target.SourceAnswered
                        ? LibraryStatusRefusalKind.InstanceRefused
                        : LibraryStatusRefusalKind.InstanceUnreachable));
        }

        var answered = card == LibraryCardKind.Video
            ? await ReadSceneCardsAsync(cards, sceneCards, target, source, asked, ct)
                .ConfigureAwait(false)
            : await cards
                .ReadEntityCardsAsync(
                    target.Instance,
                    EntityKindOf(card),
                    target.Binding,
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

    // Rows come back in the requested order, and a card the identity read answered nothing for
    // carries a null reading.
    private static async Task<(IReadOnlyList<LibraryStatusRow> Rows, LibraryStatusRefusalKind Dropped)>
        ReadSceneCardsAsync(
            LibraryStatusPort cards,
            ILibraryCardIdentityPort sceneCards,
            MonitoringTarget target,
            MetadataSource source,
            IReadOnlyList<int> coveIds,
            CancellationToken ct)
    {
        var identities = await sceneCards.ResolveAsync(coveIds, source, ct)
            .ConfigureAwait(false);

        var answered = await cards.ReadSceneCardsAsync(
                target.Instance,
                target.Binding,
                identities,
                ct)
            .ConfigureAwait(false);

        return (
            [.. coveIds.Select(coveId => new LibraryStatusRow(
                coveId,
                answered.Readings.TryGetValue(coveId, out var reading) ? reading : null))],
            answered.Dropped);
    }

    // A page-wide refusal needs both halves: a read of the instance gave no usable answer, and no
    // card on the page established whether the instance holds it. Reads that all answered establish
    // no page-wide reason, because an unresolved or unreadable identifier is a fact about one card
    // and that card already shows it by drawing no badge. An
    // excluded card comes off the exclusion list, which says nothing about whether the batch
    // answered, so it counts with the cards nothing was established for.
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

    // A parse that succeeds is not the same as a member: the enum's underlying type accepts an
    // integer that names no member, so IsDefined is checked too.
    private static bool TryReadCardKind(string kind, out LibraryCardKind card)
        => Enum.TryParse(kind, ignoreCase: true, out card) && Enum.IsDefined(card);

    private static WhisparrEntityKind EntityKindOf(LibraryCardKind card)
        => card switch
        {
            LibraryCardKind.Studio => WhisparrEntityKind.Studio,
            LibraryCardKind.Performer => WhisparrEntityKind.Performer,
            _ => throw new ArgumentOutOfRangeException(
                nameof(card), card, "This card kind names no entity this product monitors."),
        };
}
