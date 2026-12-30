using System.Text.Json.Nodes;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>
/// <c>CutoffName</c> is null where the profile allows no upgrade: Whisparr keeps a cutoff on it and
/// does not use it. It is null too where the profile does not list its own cutoff, so
/// <c>UpgradesAllowed</c> says whether Whisparr takes a better file.
/// </summary>
internal sealed record OfferedQualityProfile(int Id, string Name, string? CutoffName, bool? UpgradesAllowed);

/// <summary>
/// In Whisparr's own order, because an add takes the first where nothing is chosen. <c>First</c> is
/// null where the first row names no profile.
/// </summary>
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

    // Whisparr accepts an id below one, and an entity stored with it can never download anything.
    private static OfferedQualityProfile? ProfileIn(JsonObject row)
        => PositiveId(row) is { } id
            ? new OfferedQualityProfile(
                id,
                Text(row, "name") ?? "",
                CutoffNameOf(row),
                Flag(row, "upgradeAllowed"))
            : null;

    // The cutoff is an id, so it is looked up in the profile's own items. A group is matched on the
    // item's id and a single quality on its quality's. Whisparr takes no quality inside a group as
    // a cutoff.
    private static string? CutoffNameOf(JsonObject profile)
        => Flag(profile, "upgradeAllowed") is true && WholeNumber(profile, "cutoff") is { } cutoff
            ? (profile["items"] as JsonArray)?.OfType<JsonObject>()
                .Select(item => item["quality"] as JsonObject ?? item)
                .Where(named => WholeNumber(named, "id") == cutoff)
                .Select(named => RenderedText(named, "name"))
                .FirstOrDefault()
            : null;
}
