using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>
/// A null member is one the row carried no value for. <c>InstanceId</c> is Whisparr's own id for
/// the entry and <c>Path</c> the folder it records it at. <c>Hidden</c> is true for a performer
/// Whisparr knows only from a scene's credits and keeps off its own lists. <c>FilePath</c> is where
/// Whisparr last saw the file of a scene, and <c>FileName</c> the same under <c>Path</c>.
/// <c>AwaitsRefresh</c> is as in <see cref="RegisteredScene"/>.
/// </summary>
internal sealed record WhisparrHeldCard(
    bool? Monitored, bool? HasFile, int? InstanceId, string? Path, bool? Hidden, string? Title,
    string? FilePath, string? FileName, int? QualityProfileId, bool AwaitsRefresh)
{
    internal WhisparrEntityState State
        => Monitored switch
        {
            true => WhisparrEntityState.Monitored,
            false => WhisparrEntityState.Unmonitored,
            null => WhisparrEntityState.StatusUnknown,
        };
}

internal static class HeldCardProjector
{
    /// <summary>
    /// The rows of <paramref name="body"/> whose foreign identifier is one of <paramref
    /// name="asked"/>, compared without case. Null where the answer is not a list of rows.
    /// </summary>
    /// <remarks>
    /// A scene row's stash id is never read, because a Whisparr that reads ThePornDB fills it with
    /// the StashDB one or leaves it empty. An item of another type than <paramref name="itemType"/> is
    /// skipped. A studio or performer row carries no item type, and counts as a scene here.
    /// </remarks>
    internal static IReadOnlyDictionary<string, WhisparrHeldCard>? ByForeignId(
        string? body, IReadOnlyCollection<string> asked, WhisparrItemType itemType = WhisparrItemType.Scene)
    {
        if (ArrayIn(body) is not { } rows)
        {
            return null;
        }

        var wanted = CallerSpellings(asked);
        var found = new Dictionary<string, WhisparrHeldCard>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (row is not JsonObject entry || ItemTypeOf(entry) != itemType)
            {
                continue;
            }

            var named = Text(entry, "foreignId");
            if (named is { Length: > 0 } spelled && wanted.TryGetValue(spelled, out var asAsked))
            {
                found[asAsked] = CardOf(entry);
            }
        }

        return found;
    }

    internal static WhisparrHeldCard CardOf(JsonObject entry)
    {
        var file = entry["movieFile"] as JsonObject;
        return new WhisparrHeldCard(
            Monitored(entry),
            Flag(entry, "hasFile"),
            PositiveId(entry),
            Text(entry, "path"),
            HiddenIn(entry),
            Text(entry, "title"),
            NonBlankText(file, "path"),
            NonBlankText(file, "relativePath"),
            PositiveId(entry, "qualityProfileId"),
            RegisteredScene.AwaitsRefreshIn(entry));
    }

    // Whisparr spells its visibility enum in lowercase.
    private static bool? HiddenIn(JsonObject row)
        => Text(row, "visibility") switch
        {
            "hidden" => true,
            "visible" => false,
            _ => null,
        };
}
