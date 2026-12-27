using System.Runtime.CompilerServices;
using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Extensions.Shared;

namespace Renamer;

/// <summary>Narrows a page of entity ids to the ones a principal may act on.</summary>
internal delegate Task<IReadOnlyList<int>> AllowedIds(
    RenamerFileKind kind, IReadOnlyList<int> ids, CancellationToken ct);

// The request path and the detached job bodies both authorize entities, so the kind mapping this
// extension owns sits beside the shared decision rather than once per caller.
internal static class EntityAccessGuard
{
    internal static string EntityKindOf(RenamerFileKind kind) => kind switch
    {
        RenamerFileKind.Image => EntityKinds.Image,
        RenamerFileKind.Audio => EntityKinds.Audio,
        RenamerFileKind.Text => EntityKinds.Text,
        RenamerFileKind.Video => EntityKinds.Video,
    };

    // Cove models entity permissions per kind, so renaming an image requires images.write, never the
    // video permission.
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

    // Walks one kind's ids a database page at a time and yields what the caller may act on. The cursor
    // moves past the whole page, so no id is examined twice, and a page with no allowed id is skipped
    // rather than ending the walk.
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
