using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Scene;

// ReadDidNotComplete says the profile read established nothing, so the two names are absent for a
// reason that is not about the scene.
internal readonly record struct SceneProfileNames(
    string? ProfileName, string? CutoffName, bool ReadDidNotComplete);

// The cutoff is an id on the profile, not a name, and not a member of the scene at all, so it
// resolves against the profile's own items or it resolves to nothing. An id there names either one
// quality or a whole group of them. Whisparr keeps the id on a profile that allows no
// upgrades and does not use it there, so it is named only where the profile allows them.
internal static class SceneCutoffProjector
{
    // A null answer, an unsuccessful one and one that cannot be read each establish nothing. A
    // profile a readable list does not carry is an absence the list itself reported.
    internal static SceneProfileNames Project(WhisparrResponse? profiles, int? qualityProfileId)
    {
        if (profiles?.Outcome() is not MonitorRefusalKind.None || ArrayIn(profiles.Body) is not { } listed)
        {
            return new SceneProfileNames(null, null, ReadDidNotComplete: true);
        }

        if (qualityProfileId is not { } wanted
            || listed.OfType<JsonObject>().FirstOrDefault(row => PositiveId(row) == wanted) is not { } profile)
        {
            return default;
        }

        return new SceneProfileNames(
            RenderedText(profile, "name"),
            Flag(profile, "upgradeAllowed") is true && WholeNumber(profile, "cutoff") is { } cutoff
                ? NameOf(profile, cutoff)
                : null,
            ReadDidNotComplete: false);
    }

    // Only a group carries an id of its own, so a group is matched on the item's id and a single
    // quality on its quality's. A group's leaves are walked too, because a group's members are
    // where the qualities under it are declared.
    private static string? NameOf(JsonObject profile, long cutoff)
    {
        foreach (var item in ItemsOf(profile))
        {
            if (WholeNumber(item, "id") == cutoff)
            {
                return RenderedText(item, "name");
            }

            var named = ItemsOf(item).Prepend(item)
                .Select(quality => QualityNameIn(quality, cutoff))
                .FirstOrDefault(name => name is not null);
            if (named is not null)
            {
                return named;
            }
        }

        return null;
    }

    private static IEnumerable<JsonObject> ItemsOf(JsonObject holder)
        => (holder["items"] as JsonArray)?.OfType<JsonObject>() ?? [];

    private static string? QualityNameIn(JsonObject item, long cutoff)
        => item["quality"] is JsonObject quality && WholeNumber(quality, "id") == cutoff
            ? RenderedText(quality, "name")
            : null;
}
