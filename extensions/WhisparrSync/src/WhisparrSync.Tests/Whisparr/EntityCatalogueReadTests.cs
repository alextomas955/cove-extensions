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

    // The recorded row carries a full-length overview, so fifteen thousand of it is the answer a
    // real large studio gives.
    [Fact]
    public async Task AStudioOfFifteenThousandRecordedRowsIsReadWhole()
    {
        var recorded = JsonNode.Parse(ProbeFixtures.Read(RecordedMovie))!["response"]![0]!.AsObject();

        var catalogue = await Over(Streaming(15_000, index =>
            {
                var row = recorded.DeepClone().AsObject();
                row["id"] = index + 1;
                row["foreignId"] = "scene-" + index.ToString(CultureInfo.InvariantCulture);
                return row.ToJsonString();
            }))
            .ReadEntityCatalogueAsync(WhisparrEntityKind.Studio, "a-studio", TestCt);

        Assert.Equal(WhisparrCatalogueRefusal.None, catalogue.Refusal);
        Assert.Equal(15_000, catalogue.Scenes!.Count);
    }

    // The filler sits in a field the projection drops, so what the read would hold is a few scenes
    // and what it would read is the whole of an answer no instance should send.
    [Fact]
    public async Task AWorksAnswerLongerThanItsBoundIsRefusedRatherThanListedInPart()
    {
        var filler = new string('p', 1024 * 1024);
        var rows = (int)(WhisparrTransport.MaxWorksResponseBytes / filler.Length) + 2;

        var catalogue = await Over(Streaming(rows, index => new JsonObject
        {
            ["id"] = index + 1,
            ["foreignId"] = "scene-" + index.ToString(CultureInfo.InvariantCulture),
            ["itemType"] = "scene",
            ["path"] = filler,
        }.ToJsonString()))
            .ReadEntityCatalogueAsync(WhisparrEntityKind.Studio, "a-studio", TestCt);

        Assert.Equal(WhisparrCatalogueRefusal.TooLargeToRead, catalogue.Refusal);
        Assert.Null(catalogue.Scenes);
    }

    [Fact]
    public async Task AWorksAnswerListingMoreScenesThanItsBoundIsRefusedRatherThanListedInPart()
    {
        var catalogue = await Over(Streaming(WhisparrInstance.MaxCatalogueScenes + 1, index =>
                "{\"foreignId\":\"s" + index.ToString(CultureInfo.InvariantCulture) + "\"}"))
            .ReadEntityCatalogueAsync(WhisparrEntityKind.Performer, "a-performer", TestCt);

        Assert.Equal(WhisparrCatalogueRefusal.TooLargeToRead, catalogue.Refusal);
        Assert.Null(catalogue.Scenes);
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

    private const string RecordedMovie = "whisparr-v5-5.0.0.320-movie-by-stashid.json";

    private static IWhisparrClient Over(HttpStatusCode status, string answer)
        => TestWhisparrClient.Over(BodyRecordingHandler.Answering(status, answer));

    private static IWhisparrClient Over(HttpMessageHandler handler) => TestWhisparrClient.Over(handler);

    // Composed as it is read, so an answer of any length costs the test one row at a time.
    private static StreamingHandler Streaming(int count, Func<int, string> row)
        => new StreamingHandler(() => new RowStream(count, row));

    private sealed class StreamingHandler(Func<Stream> body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(body()),
            });
    }

    private sealed class RowStream(int count, Func<int, string> row) : Stream
    {
        private int _next = -1;
        private bool _closed;
        private ReadOnlyMemory<byte> _pending;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
            => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            while (_pending.IsEmpty)
            {
                if (_closed)
                {
                    return 0;
                }

                _pending = Encoding.UTF8.GetBytes(NextText());
            }

            var copied = Math.Min(buffer.Length, _pending.Length);
            _pending.Span[..copied].CopyTo(buffer);
            _pending = _pending[copied..];
            return copied;
        }

        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(Read(buffer.Span));

        public override Task<int> ReadAsync(
            byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => Task.FromResult(Read(buffer.AsSpan(offset, count)));

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private string NextText()
        {
            var at = _next++;
            if (at < 0)
            {
                return "[";
            }

            if (at < count)
            {
                return (at > 0 ? "," : string.Empty) + row(at);
            }

            _closed = true;
            return "]";
        }
    }
}
