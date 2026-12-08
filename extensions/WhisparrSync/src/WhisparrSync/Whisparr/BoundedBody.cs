using System.Text;

namespace WhisparrSync.Whisparr;

// The read every buffered answer goes through, from the instance and from a metadata provider
// alike. A truncated body parses as a valid short answer, so a body past the bound is discarded
// rather than returned as far as it was read.
internal static class BoundedBody
{
    private const int ReadChunkBytes = 64 * 1024;

    // Null when the body is longer than maxBytes. One byte past the bound tells an answer at the
    // bound from one over it.
    internal static async Task<MemoryStream?> ReadAsync(
        HttpContent content, long maxBytes, CancellationToken ct)
    {
        var ceiling = maxBytes + 1;
        var stream = await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            var buffered = new MemoryStream();
            var chunk = new byte[ReadChunkBytes];

            while (buffered.Length < ceiling)
            {
                var wanted = (int)Math.Min(chunk.Length, ceiling - buffered.Length);
                var read = await stream.ReadAsync(chunk.AsMemory(0, wanted), ct).ConfigureAwait(false);
                if (read == 0)
                {
                    return buffered;
                }

                await buffered.WriteAsync(chunk.AsMemory(0, read), ct).ConfigureAwait(false);
            }

            await buffered.DisposeAsync().ConfigureAwait(false);
            return null;
        }
    }

    // Null when the body is longer than WhisparrTransport.MaxResponseBytes.
    internal static async Task<string?> ReadTextAsync(HttpContent content, CancellationToken ct)
    {
        using var buffered = await ReadAsync(content, WhisparrTransport.MaxResponseBytes, ct)
            .ConfigureAwait(false);
        return buffered is null ? null : Decode(EncodingFor(content), buffered);
    }

    // Decoded without the encoding's preamble, which a framework-level string read also skips. A
    // preamble left in place puts U+FEFF at the front, and every reader of a body here parses it as
    // JSON: the parse fails and each answers null, so a BOM-prefixed answer would read as holding
    // nothing, with nothing saying why.
    private static string Decode(Encoding encoding, MemoryStream buffered)
    {
        var preamble = encoding.Preamble;
        var buffer = buffered.GetBuffer();
        var length = (int)buffered.Length;
        var offset = length >= preamble.Length
            && buffer.AsSpan(0, preamble.Length).SequenceEqual(preamble)
                ? preamble.Length
                : 0;

        return encoding.GetString(buffer, offset, length - offset);
    }

    // The charset the answer names, which is what a framework-level string read honours. Decoding as
    // UTF-8 unconditionally would change what a non-UTF-8 answer says.
    private static Encoding EncodingFor(HttpContent content)
    {
        var charset = content.Headers.ContentType?.CharSet?.Trim('"');
        if (string.IsNullOrWhiteSpace(charset))
        {
            return Encoding.UTF8;
        }

        try
        {
            return Encoding.GetEncoding(charset);
        }
        catch (ArgumentException)
        {
            return Encoding.UTF8;
        }
    }
}
