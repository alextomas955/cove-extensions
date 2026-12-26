namespace WhisparrSync.Options;

// Shortens a string whose length something outside this product decides. Each caller declares its
// own ceiling.
internal static class BoundedText
{
    // A null is returned as null, so a member that distinguishes "never set" from "empty" keeps
    // that distinction and a member that does not coalesces at its own accessor.
    internal static string? Shorten(string? text, int maxLength)
        => text is null || text.Length <= maxLength ? text : text[..maxLength];
}
