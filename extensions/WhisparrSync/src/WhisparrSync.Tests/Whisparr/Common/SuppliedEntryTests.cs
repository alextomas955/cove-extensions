using System.Text.Json.Nodes;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

// A link in an entity's folder is named after the identity of the file it points at, so an instance
// parsing a studio and a date out of a file name reads nothing out of one. This covers what is
// composed when the answer is supplied instead.
public class SuppliedEntryTests
{
    private static JsonObject Entry()
        => new()
        {
            ["path"] = "/data/.wsync/325632/deadbeef-1234.mp4",
            ["quality"] = new JsonObject { ["quality"] = new JsonObject { ["id"] = 7 } },
            ["languages"] = new JsonArray(new JsonObject { ["id"] = 1 }),
        };

    [Fact]
    public void AnEntryNamesTheSceneRowAlone()
    {
        var composed = WhisparrPayloadReader.IdentifiedEntry(Entry(), 88);

        Assert.Equal(88, composed["movieId"]!.GetValue<int>());
        Assert.Null(composed["seriesId"]);
        Assert.Null(composed["episodeIds"]);
    }
}
