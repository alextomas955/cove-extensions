using Cove.Core.Auth;
using WhisparrSync.Contracts;

namespace WhisparrSync.Api;

/// <summary>
/// Whisparr's own words about a download or about itself. They can hold a path on its disk or the
/// address of a download client, which Cove shows only to an account that may read files.
/// </summary>
internal static class WhisparrText
{
    internal static bool MayRead(CovePrincipal? caller) => caller?.Has(Permissions.FilesRead) is true;

    /// <summary>The downloads as the account may see them, with what it may do with them.</summary>
    /// <param name="downloads">Null is none.</param>
    internal static IReadOnlyList<SceneDownload> For(
        CovePrincipal? caller, IReadOnlyList<SceneDownload>? downloads)
        =>
        [
            .. (downloads ?? []).Select(download => download with
            {
                Reason = MayRead(caller) ? download.Reason : null,
                CanBeRemoved = download.CanBeRemoved && RoutePermissions.MayRemoveDownloads(caller),
            }),
        ];

    // Whisparr can make the address of the page out of the message.
    internal static WhisparrHealthMessage For(CovePrincipal? caller, WhisparrHealthMessage message)
        => MayRead(caller) ? message : message with { Message = null, WikiUrl = null };
}
