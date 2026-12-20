using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

public sealed class EntityCatalogueReadTests
{
    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // A studio's works answer lists every scene the instance knows for it in one array, so a large
    // studio's answer passes the size any one buffered answer is read to.
    [Fact]
    public async Task AWorksAnswerLargerThanTheReadBoundIsReadWhole()
    {
        var overview = new string('o', 4096);
        var rows = new JsonArray();
        for (var index = 0; index < 2100; index++)
        {
            rows.Add(new JsonObject
            {
                ["id"] = index + 1,
                ["foreignId"] = "scene-" + index.ToString(CultureInfo.InvariantCulture),
                ["title"] = "Scene " + index.ToString(CultureInfo.InvariantCulture),
                ["itemType"] = "scene",
                ["overview"] = overview,
                ["monitored"] = false,
                ["hasFile"] = false,
            });
        }

        var answer = rows.ToJsonString();
        Assert.True(Encoding.UTF8.GetByteCount(answer) > WhisparrTransport.MaxResponseBytes);

        var catalogue = await Over(HttpStatusCode.OK, answer)
            .ReadEntityCatalogueAsync(WhisparrEntityKind.Studio, "a-studio", TestCt);

        Assert.Equal(WhisparrCatalogueRefusal.None, catalogue.Refusal);
        Assert.Equal(2100, catalogue.Scenes!.Count);
        var last = catalogue.Scenes[^1];
        Assert.Equal(("scene-2099", "Scene 2099", 2100), (last.ProviderSceneId, last.Title, last.InstanceSceneId));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "", WhisparrCatalogueRefusal.EntityNotHeld)]
    [InlineData(HttpStatusCode.InternalServerError, "[]", WhisparrCatalogueRefusal.NotReached)]
    [InlineData(HttpStatusCode.OK, "{}", WhisparrCatalogueRefusal.NotReached)]
    [InlineData(HttpStatusCode.OK, "", WhisparrCatalogueRefusal.NotReached)]
    public async Task AnAnswerThatListsNoRowsIsRefusedForItsCause(
        HttpStatusCode status, string answer, WhisparrCatalogueRefusal refusal)
    {
        var catalogue = await Over(status, answer)
            .ReadEntityCatalogueAsync(WhisparrEntityKind.Performer, "a-performer", TestCt);

        Assert.Equal(refusal, catalogue.Refusal);
        Assert.Null(catalogue.Scenes);
    }

    private static IWhisparrClient Over(HttpStatusCode status, string answer)
        => TestWhisparrClient.Over(BodyRecordingHandler.Answering(status, answer));
}
