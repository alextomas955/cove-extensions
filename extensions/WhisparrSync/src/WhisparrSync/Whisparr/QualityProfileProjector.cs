using System.Text.Json.Nodes;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>One quality profile an instance offers.</summary>
/// <remarks>
/// CutoffName is null where the profile allows no upgrade: the instance keeps a cutoff on it and does
/// not use it there.
/// </remarks>
internal sealed record OfferedQualityProfile(int Id, string Name, string? CutoffName);

/// <summary>The quality profiles an instance offers, in its own order.</summary>
/// <remarks>
/// First is what an add names where nothing is chosen: the first row, and null where that row names no
/// profile. A sort would make the choice depend on this code rather than on the instance.
/// </remarks>
internal sealed record OfferedQualityProfiles(
    IReadOnlyList<OfferedQualityProfile> Offered, OfferedQualityProfile? First);

internal static class QualityProfileProjector
{
    // Null where the answer is no list, which is not the same as a list holding nothing.
    internal static OfferedQualityProfiles? ListIn(string body)
    {
        if (ArrayIn(body) is not { } rows)
        {
            return null;
        }

        var read = rows.Select(row => row is JsonObject profile ? ProfileIn(profile) : null).ToList();
        return new OfferedQualityProfiles([.. read.OfType<OfferedQualityProfile>()], read.FirstOrDefault());
    }

    // The instance accepts an id below one and echoes it back. An entity stored with it can never
    // acquire anything, so such a row is no choice.
    private static OfferedQualityProfile? ProfileIn(JsonObject row)
        => PositiveId(row) is { } id
            ? new OfferedQualityProfile(
                id,
                Text(row, "name") ?? "",
                CutoffNameOf(row))
            : null;

    // The cutoff is an id on the profile and not a name, so it is resolved against the profile's own
    // items. Only a group carries an id of its own, so a group is matched on the item's id and a single
    // quality on its quality's. The instance takes no quality inside a group as a cutoff.
    private static string? CutoffNameOf(JsonObject profile)
        => Flag(profile, "upgradeAllowed") is true && WholeNumber(profile, "cutoff") is { } cutoff
            ? (profile["items"] as JsonArray)?.OfType<JsonObject>()
                .Select(item => item["quality"] as JsonObject ?? item)
                .Where(named => WholeNumber(named, "id") == cutoff)
                .Select(named => RenderedText(named, "name"))
                .FirstOrDefault()
            : null;
}
