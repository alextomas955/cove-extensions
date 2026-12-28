namespace WhisparrSync.Missing;

// The UI's own URL module writes this encoding, and a difference between the two answers an
// unfiltered page that looks correct. Each pair is its own percent-encoded segment, so a value can
// hold either separator.
internal static class MissingFilterForm
{
    internal const char PairSeparator = ',';

    internal const char KeySeparator = ':';

    // A malformed segment is skipped, so an edited link still narrows by the rest.
    internal static IReadOnlyDictionary<string, string> Read(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        var filters = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in raw.Split(PairSeparator))
        {
            var at = pair.IndexOf(KeySeparator, StringComparison.Ordinal);
            if (at <= 0)
            {
                continue;
            }

            var key = Uri.UnescapeDataString(pair[..at]);
            var value = Uri.UnescapeDataString(pair[(at + 1)..]);
            if (key.Length > 0 && value.Length > 0)
            {
                filters[key] = value;
            }
        }

        return filters;
    }
}
