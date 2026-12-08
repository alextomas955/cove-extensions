using System.Text.Json;
using WhisparrSync.Contracts;
using WhisparrSync.Missing;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Missing;

public sealed class SceneRowProjectorTests
{
    private const string FixtureName = "whisparr-v5-5.0.0.320-movie-by-stashid.json";

    [Theory]
    [InlineData(true, MissingSceneState.Monitored)]
    [InlineData(false, MissingSceneState.Unmonitored)]
    public void AHeldRowReadsAsMonitoredOrUnmonitoredFromItsOwnField(
        bool monitored, MissingSceneState expected)
    {
        var row = JsonDocument.Parse(RecordedRow()).RootElement[0];

        var read = SceneRowProjector.ReadRow(
            new WhisparrResponse(200, "application/json", RowWithMonitored(row, monitored)));

        Assert.Equal(expected, read.State);
    }

    // The instance answers a scene it does not hold with a success and an empty list, not a
    // not-found, so the absence is read out of the body.
    [Fact]
    public void AnEmptyListIsNotAddedRatherThanUnknown()
    {
        var absent = JsonDocument.Parse(ProbeFixtures.Read(FixtureName))
            .RootElement.GetProperty("absentResponse")
            .GetRawText();

        var read = SceneRowProjector.ReadRow(new WhisparrResponse(200, "application/json", absent));

        Assert.Equal(MissingSceneState.NotAdded, read.State);
    }

    private static string RowWithMonitored(JsonElement row, bool monitored)
    {
        var rewritten = new System.Text.Json.Nodes.JsonObject();
        foreach (var member in row.EnumerateObject())
        {
            rewritten[member.Name] = member.Name == "monitored"
                ? monitored
                : System.Text.Json.Nodes.JsonNode.Parse(member.Value.GetRawText());
        }

        return new System.Text.Json.Nodes.JsonArray(rewritten).ToJsonString();
    }

    private static string RecordedRow()
        => JsonDocument.Parse(ProbeFixtures.Read(FixtureName))
            .RootElement.GetProperty("response")
            .GetRawText();
}
