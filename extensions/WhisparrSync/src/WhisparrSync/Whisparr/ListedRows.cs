using System.Buffers;
using System.IO.Pipelines;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace WhisparrSync.Whisparr;

/// <summary>The rows of the list that a JSON object holds under one member, as the answer arrives.</summary>
/// <remarks>
/// Each row is dropped before the next, so a list of any length costs one row. A row that is not a
/// JSON object is passed over.
/// </remarks>
internal sealed class ListedRows
{
    // The depth of a member of the answer, and of a row in the list that a member holds.
    private const int MemberDepth = 1;
    private const int RowDepth = 2;

    private readonly string _member;
    private JsonReaderState _state;
    private bool _named;
    private bool _inList;
    private bool _found;

    private ListedRows(string member) => _member = member;

    /// <summary>The rows of <paramref name="member"/> in <paramref name="answer"/>.</summary>
    /// <exception cref="JsonException">
    /// The answer holds no such list, or it does not reach its end.
    /// </exception>
    internal static async IAsyncEnumerable<JsonObject> In(
        Stream answer, string member, [EnumeratorCancellation] CancellationToken ct)
    {
        var rows = new ListedRows(member);
        var arriving = PipeReader.Create(answer);
        var arrived = new List<JsonObject>();
        bool last;
        do
        {
            var read = await arriving.ReadAsync(ct).ConfigureAwait(false);
            last = read.IsCompleted;
            arrived.Clear();
            arriving.AdvanceTo(rows.Take(read.Buffer, last, arrived), read.Buffer.End);
            foreach (var row in arrived)
            {
                yield return row;
            }
        }
        while (!last);

        if (!rows._found)
        {
            throw new JsonException("The answer does not hold the list.");
        }
    }

    // Answers where the next part starts: after the last value that arrived whole.
    private SequencePosition Take(ReadOnlySequence<byte> part, bool last, List<JsonObject> into)
    {
        var reader = new Utf8JsonReader(part, last, _state);
        while (true)
        {
            var before = reader;
            if (!reader.Read() || !TakeToken(ref reader, into))
            {
                _state = before.CurrentState;
                return before.Position;
            }
        }
    }

    // False where a row started that has not arrived whole.
    private bool TakeToken(ref Utf8JsonReader reader, List<JsonObject> into)
    {
        if (reader.CurrentDepth == MemberDepth)
        {
            _inList = _named && reader.TokenType is JsonTokenType.StartArray;
            _found |= _inList;
            _named = reader.TokenType is JsonTokenType.PropertyName && reader.ValueTextEquals(_member);
        }
        else if (_inList && reader.CurrentDepth == RowDepth && reader.TokenType is JsonTokenType.StartObject)
        {
            var whole = reader;
            if (!whole.TrySkip())
            {
                return false;
            }

            into.Add(JsonNode.Parse(ref reader)!.AsObject());
        }

        return true;
    }
}
