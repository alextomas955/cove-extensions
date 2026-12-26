using System.IO.Pipelines;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

// Whisparr answers every scene it lists for a studio in one array, with no paging, and the page of
// missing scenes is made from it.
public sealed class EntityCatalogueReadTests
{
    // The recorded row has an overview of full length, so this is the answer a real large studio gives.
    [Fact]
    public async Task ALargeStudioIsListedWholeThoughItsAnswerPassesTheLimitOfAnyOtherRead()
    {
        const int Listed = 15_000;
        var recorded = JsonNode.Parse(
            ProbeFixtures.Read("whisparr-v5-5.0.0.320-movie-by-stashid.json"))!["response"]![0]!.AsObject();
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var sent = 0L;
        AnswerTheListWith(host, () => Streaming(Listed, index =>
        {
            recorded["id"] = index + 1;
            recorded["foreignId"] = $"scene-{index}";
            var row = recorded.ToJsonString();
            sent += row.Length;
            return row;
        }));

        var page = await ReadAsync(host);

        Assert.True(sent > WhisparrTransport.MaxResponseBytes);
        Assert.Equal(MissingRefusalKind.None, page.Refusal);
        Assert.Equal((Listed, Listed), (page.InstanceCatalogueCount, page.CatalogueSize));
    }

    // Listed in part, the page would state that nothing else is missing. The filler stands in a member
    // that is not kept, so the first case is about what is read and the second about what is held.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnAnswerPastEitherLimitIsRefusedAndNoPartOfItIsShown(bool tooManyBytes)
    {
        var filler = new string('p', 1024 * 1024);
        await using var host = await ExampleLibrary.StartAsync(held: true);
        AnswerTheListWith(host, () => tooManyBytes
            ? Streaming(
                (int)(WhisparrTransport.MaxWorksResponseBytes / filler.Length) + 2,
                index => $$"""{"id":{{index + 1}},"foreignId":"scene-{{index}}","path":"{{filler}}"}""")
            : Streaming(
                WhisparrInstance.MaxCatalogueScenes + 1, index => $$"""{"foreignId":"s{{index}}"}"""));

        var page = await ReadAsync(host);

        Assert.Equal(MissingRefusalKind.WhisparrCatalogueTooLarge, page.Refusal);
        Assert.Empty(page.Cards);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "", MissingRefusalKind.EntityNotInWhisparr)]
    [InlineData(HttpStatusCode.InternalServerError, "[]", MissingRefusalKind.WhisparrCatalogueNotRead)]
    [InlineData(HttpStatusCode.OK, "{}", MissingRefusalKind.WhisparrCatalogueNotRead)]
    [InlineData(HttpStatusCode.OK, "", MissingRefusalKind.WhisparrCatalogueNotRead)]
    public async Task AnAnswerThatIsNoListIsRefusedForItsCause(
        HttpStatusCode status, string answer, MissingRefusalKind refusal)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        AnswerTheListWith(host, () => WhisparrDouble.Json(status, answer));

        Assert.Equal(refusal, (await ReadAsync(host)).Refusal);
    }

    private static Task<MissingPageView> ReadAsync(WhisparrSyncHost host)
        => host.GetAsync<MissingPageView>("entity/studio/1/missing");

    private static void AnswerTheListWith(WhisparrSyncHost host, Func<HttpResponseMessage> answer)
        => host.Whisparr.Answering = sent
            => sent.Is(HttpMethod.Get, $"studio/{ExampleLibrary.Studio}/works") ? answer() : null;

    // Made as it is read, so an answer of any length costs the case one row at a time.
    private static HttpResponseMessage Streaming(int count, Func<int, string> row)
    {
        var body = new Pipe();
        _ = WriteAsync();
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body.Reader.AsStream()) };

        async Task WriteAsync()
        {
            for (var index = 0; index < count; index++)
            {
                var written = await body.Writer.WriteAsync(
                    Encoding.UTF8.GetBytes((index == 0 ? "[" : ",") + row(index)));
                if (written.IsCompleted)
                {
                    return;
                }
            }

            await body.Writer.WriteAsync("]"u8.ToArray());
            await body.Writer.CompleteAsync();
        }
    }
}
