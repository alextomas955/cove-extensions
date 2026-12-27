namespace WhisparrSync.Options;

// Shortens a string whose length something outside this extension decides.
internal static class BoundedText
{
    internal static string? Shorten(string? text, int maxLength)
        => text is null || text.Length <= maxLength ? text : text[..maxLength];
}
