using System.Runtime.CompilerServices;
using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Extensions.Shared;

namespace Renamer;

/// <summary>The given ids that the caller may act on.</summary>
internal delegate Task<IReadOnlyList<int>> AllowedIds(
    RenamerFileKind kind, IReadOnlyList<int> ids, CancellationToken ct);

internal static class EntityAccessGuard
{
    internal static string EntityKindOf(RenamerFileKind kind) => kind switch
    {
        RenamerFileKind.Image => EntityKinds.Image,
        RenamerFileKind.Audio => EntityKinds.Audio,
        RenamerFileKind.Text => EntityKinds.Text,
        RenamerFileKind.Video => EntityKinds.Video,
    };

    internal static (string Read, string Write) PermissionsFor(RenamerFileKind kind) => kind switch
    {
        RenamerFileKind.Image => (Permissions.ImagesRead, Permissions.ImagesWrite),
        RenamerFileKind.Audio => (Permissions.AudiosRead, Permissions.AudiosWrite),
        RenamerFileKind.Text => (Permissions.TextsRead, Permissions.TextsWrite),
        RenamerFileKind.Video => (Permissions.VideosRead, Permissions.VideosWrite),
    };

    internal static Task<IReadOnlyList<int>> AllowedOnlyAsync(
        IAuthorizationService authz, CovePrincipal? caller, RenamerFileKind kind, string permission,
        IReadOnlyList<int> ids, CancellationToken ct)
        => EntityAuthorization.AllowedOnlyAsync(
            authz, caller, EntityKindOf(kind), permission, ids, ct);

    // The cursor moves past the whole page, so a page with no allowed id does not end the walk.
    internal static async IAsyncEnumerable<IReadOnlyList<int>> AllowedPagesAsync(
        RenamerFileKind kind,
        Func<int, CancellationToken, Task<IReadOnlyList<int>>> loadPageAfter,
        AllowedIds allowedIds,
        [EnumeratorCancellation] CancellationToken ct)
    {
        int after = 0;
        while (true)
        {
            var page = await loadPageAfter(after, ct);
            if (page.Count == 0)
            {
                yield break;
            }

            after = page[^1];

            var allowed = await allowedIds(kind, page, ct);
            if (allowed.Count > 0)
            {
                yield return allowed;
            }
        }
    }
}
