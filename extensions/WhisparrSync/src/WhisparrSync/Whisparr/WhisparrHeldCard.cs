using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>What an instance holds for one card.</summary>
/// <remarks>
/// A null member is one the answering row carried no value for. <c>InstanceId</c> is the instance's
/// own id for the entry and <c>Path</c> is the folder it records the entry at. <c>Hidden</c> is
/// true for an entry the instance keeps off its own lists, which it does with a performer it only
/// knows from a scene's credits.
/// </remarks>
internal sealed record WhisparrHeldCard(bool? Monitored, bool? HasFile, int? InstanceId, string? Path, bool? Hidden)
{
    internal WhisparrEntityState State
        => Monitored switch
        {
            true => WhisparrEntityState.Monitored,
            false => WhisparrEntityState.Unmonitored,
            null => WhisparrEntityState.StatusUnknown,
        };
}

/// <summary>
/// Reduces one list answer to the cards the caller asked about.
/// </summary>
/// <remarks>
/// Every reduction is keyed by the caller's own identifiers, so a whole catalogue reduces to at most
/// as many entries as were asked about and nothing here grows with the instance's holdings.
/// </remarks>
internal static class HeldCardProjector
{
    /// <summary>
    /// The rows of <paramref name="body"/> whose foreign identifier is one of <paramref name="asked"/>.
    /// </summary>
    /// <remarks>
    /// Matched without regard to case: an identifier is a hexadecimal uuid and each side stored its
    /// own spelling. A row is read off its foreign id, the identifier in the source the instance
    /// reads. A scene row also carries a stash id, which an instance reading ThePornDB fills with the
    /// scene's StashDB uuid or leaves empty, so it is never read. A movie or jav item is
    /// skipped: only a scene row answers for a scene card, and a studio or performer row carries no
    /// item type.
    /// </remarks>
    /// <returns>Null where the answer is not a list of rows at all.</returns>
    internal static IReadOnlyDictionary<string, WhisparrHeldCard>? ByForeignId(
        string? body, IReadOnlyCollection<string> asked)
    {
        if (ArrayIn(body) is not { } rows)
        {
            return null;
        }

        var wanted = CallerSpellings(asked);
        var found = new Dictionary<string, WhisparrHeldCard>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (row is not JsonObject entry || !IsSceneOrUntyped(entry))
            {
                continue;
            }

            var named = Text(entry, "foreignId");
            if (named is { Length: > 0 } spelled && wanted.TryGetValue(spelled, out var asAsked))
            {
                found[asAsked] = new WhisparrHeldCard(
                    Monitored(entry),
                    Flag(entry, "hasFile"),
                    PositiveId(entry),
                    Text(entry, "path"),
                    HiddenIn(entry));
            }
        }

        return found;
    }

    // The instance spells its visibility enum in lowercase.
    private static bool? HiddenIn(JsonObject row)
        => Text(row, "visibility") switch
        {
            "hidden" => true,
            "visible" => false,
            _ => null,
        };
}
