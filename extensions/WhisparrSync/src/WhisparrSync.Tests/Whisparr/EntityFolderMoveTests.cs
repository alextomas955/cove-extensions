using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

// These cases read the serialized request rather than the arguments a seam was handed. Whether the
// instance moves terabytes is decided by what the request carries, and that is composed below the
// level a call site can see.
public sealed class EntityFolderMoveTests
{
    private const int EntityId = 9;

    private const string OldRoot = "/library/rootA";

    private const string AgreedRoot = "/library/rootB";

    private const string Folder = "Tushy";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    private static string HeldAt(string path, string root, bool hasFile = true)
        => $$"""
            {"id":{{EntityId}},"title":"{{Folder}}","foreignId":"tushy-9",
             "path":"{{path}}","rootFolderPath":"{{root}}","hasFile":{{(hasFile ? "true" : "false")}},
             "qualityProfileId":6,"monitored":true,"tags":[4,9],"itemType":"scene"}
            """;

    // The re-read is counted because the update alone records nothing readable: the instance
    // rewrites its own file record to the old file name under the new folder, which is a path
    // nothing holds until the folder is read again.
    [Fact]
    public async Task OneReadOneUpdateAndTheFolderReReadLeave()
    {
        var (answered, sent) = await MoveAsync();

        Assert.True(answered.StatusCode is >= 200 and < 300);
        Assert.Equal(
            [HttpMethod.Get, HttpMethod.Put, HttpMethod.Post],
            sent.Requests.Select(request => request.Method));
        Assert.EndsWith(
            "/api/v5/movie/" + EntityId, sent.Requests[0].Path, StringComparison.Ordinal);
        Assert.EndsWith(
            "/api/v5/movie/" + EntityId, sent.Requests[1].Path, StringComparison.Ordinal);
        Assert.EndsWith("/command", sent.Requests[2].Path, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnEntryHoldingNoFileIsNotReReadSoTheAttachIsItsOnlyImport()
    {
        var (answered, sent) = await MoveAsync(
            readAnswer: HeldAt(OldRoot + "/" + Folder, OldRoot, hasFile: false));

        Assert.True(answered.StatusCode is >= 200 and < 300);
        Assert.Equal(
            [HttpMethod.Get, HttpMethod.Put], sent.Requests.Select(request => request.Method));
    }

    // The path is what relocates an entity. The root folder alone is accepted and relocates
    // nothing.
    [Fact]
    public async Task TheUpdateCarriesThePathRecomposedUnderTheAgreedRoot()
    {
        var (_, sent) = await MoveAsync();
        var body = UpdateBody(sent);

        Assert.Equal(AgreedRoot + "/" + Folder, body["path"]!.GetValue<string>());
        Assert.Equal(AgreedRoot, body["rootFolderPath"]!.GetValue<string>());
    }

    // The folder this product built is sent as it stands. Its last segment names the entity, and
    // the entity's own held path names wherever the instance put it, so carrying that segment
    // across would move the entity to a folder no entity owns.
    [Fact]
    public async Task TheUpdateCarriesAFolderThisProductBuiltUnchanged()
    {
        var (_, sent) = await MoveAsync(entityFolder: AgreedRoot + "/.tree/4628");

        Assert.Equal(AgreedRoot + "/.tree/4628", UpdateBody(sent)["path"]!.GetValue<string>());
    }

    // Every candidate the addressing port builds is forward-slashed whichever host the instance
    // runs on, so the agreed root cannot say which separator that host resolves. A Windows instance
    // does not resolve a path joined with the other one.
    [Fact]
    public async Task TheUpdateIsSpelledWithTheSeparatorTheHeldPathUses()
    {
        var (_, sent) = await MoveAsync(readAnswer: HeldAt(@"D:\\MediaA\\" + Folder, @"D:\\MediaA"),
            agreedRoot: "D:/MediaB");
        var body = UpdateBody(sent);

        Assert.Equal(@"D:\MediaB\" + Folder, body["path"]!.GetValue<string>());
        Assert.Equal(@"D:\MediaB", body["rootFolderPath"]!.GetValue<string>());
    }

    // Absence is the guarantee, measured against a live instance holding linked
    // files under the old root: with the transfer parameter absent the bytes stay where they are. A
    // request naming it at all could move a library.
    [Fact]
    public async Task TheUpdateInstructsNoFileTransfer()
    {
        var (_, sent) = await MoveAsync();

        Assert.DoesNotContain("moveFiles", sent.Targets[1], StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(
            "moveFiles", sent.Requests[1].Body, StringComparison.OrdinalIgnoreCase);
    }

    // The update is a re-send rather than a replacement. Composing a member set here would drop the
    // instance's own tags, profile and per-year flags with nothing saying so.
    [Fact]
    public async Task AMemberTheCompositionDoesNotNameSurvivesIntoTheUpdate()
    {
        var (_, sent) = await MoveAsync();
        var body = UpdateBody(sent);

        Assert.Equal([4, 9], ((JsonArray)body["tags"]!).Select(tag => tag!.GetValue<int>()));
        Assert.Equal(6, body["qualityProfileId"]!.GetValue<int>());
        Assert.True(body["monitored"]!.GetValue<bool>());
        Assert.Equal("tushy-9", body["foreignId"]!.GetValue<string>());
    }

    // There is nothing to re-send. An update composed from a refused read would write a member set
    // this product named over an entity it never saw.
    [Fact]
    public async Task AReadTheInstanceRefusedProducesNoUpdate()
    {
        var (answered, sent) = await MoveAsync(readStatus: HttpStatusCode.NotFound);

        Assert.Equal((int)HttpStatusCode.NotFound, answered.StatusCode);
        Assert.Equal([HttpMethod.Get], sent.Requests.Select(request => request.Method));
    }

    // The status alone is a success here, so an answer handed back unchanged would count as a move
    // that happened while the entity is still registered where none of its files sit.
    [Fact]
    public async Task AReadAnsweringNothingReadableSendsNoUpdateAndIsNotAccepted()
    {
        var (answered, sent) = await MoveAsync(readAnswer: "null");

        Assert.Equal([HttpMethod.Get], sent.Requests.Select(request => request.Method));
        Assert.Equal(MonitorRefusalKind.InstanceRefused, answered.Outcome());
    }

    [Fact]
    public async Task AnUpdateTheInstanceRefusedStopsBeforeTheFolderReRead()
    {
        var (answered, sent) = await MoveAsync(updateStatus: HttpStatusCode.BadRequest);

        Assert.Equal((int)HttpStatusCode.BadRequest, answered.StatusCode);
        Assert.Equal(
            [HttpMethod.Get, HttpMethod.Put], sent.Requests.Select(request => request.Method));
    }

    // The rescan takes one scalar movie id. A body naming an id array is accepted and runs over
    // nothing.
    [Fact]
    public async Task TheReReadNamesTheRescanCommandAndTheMovedSceneAsAScalar()
    {
        var (_, sent) = await MoveAsync();
        var command = Assert.IsType<JsonObject>(JsonNode.Parse(sent.Requests[2].Body));

        Assert.Equal("RescanMovie", command["name"]!.GetValue<string>());
        Assert.Equal(EntityId, Assert.IsAssignableFrom<JsonValue>(command["movieId"]).GetValue<int>());
        Assert.Null(command["movieIds"]);
    }

    private static JsonObject UpdateBody(BodyRecordingHandler sent)
        => Assert.IsType<JsonObject>(JsonNode.Parse(sent.Requests[1].Body));

    private static async Task<(WhisparrResponse Answered, BodyRecordingHandler Sent)> MoveAsync(HttpStatusCode readStatus = HttpStatusCode.OK,
        HttpStatusCode updateStatus = HttpStatusCode.Accepted,
        string? readAnswer = null,
        string agreedRoot = AgreedRoot,
        string? entityFolder = null)
    {
        var held = readAnswer ?? HeldAt(OldRoot + "/" + Folder, OldRoot);
        var sent = BodyRecordingHandler.AnsweringEach((method, _) => Answer(method));

        (HttpStatusCode Status, string Answer) Answer(HttpMethod method)
        {
            if (method == HttpMethod.Get)
            {
                return (readStatus, held);
            }

            return method == HttpMethod.Put
                ? (updateStatus, held)
                : (HttpStatusCode.Created, """{"id":41,"name":"RescanMovie"}""");
        }

        var client = TestWhisparrClient.Over(sent);
        var answered = await client.MoveEntityFolderAsync(
            EntityId, agreedRoot, entityFolder, TestCt);

        return (answered, sent);
    }
}
