using WhisparrSync.Contracts;

namespace WhisparrSync.Api;

internal static class RouteInput
{
    internal const int MissingPerPage = 40;

    // Every scene on a page can cost a queue row, a cover read at the source and, once selected, a
    // request to Whisparr.
    internal const int MaxMissingPerPage = 100;

    internal static string? Blank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value;

    // Enum parsing accepts any number, also one that no member has. So the text has to be the name
    // of what it was read as.
    internal static bool TryReadKind<TKind>(string named, out TKind kind)
        where TKind : struct, Enum
        => Enum.TryParse(named, ignoreCase: true, out kind)
            && string.Equals(named, Enum.GetName(kind), StringComparison.OrdinalIgnoreCase);

    internal static bool TryReadEntity(EntityRoute route, out WhisparrEntityKind entityKind)
        => TryReadKind(route.Kind, out entityKind) && route.CoveId > 0;

    // Both sources issue identifiers far inside this bound: a UUID and a decimal integer.
    private const int ProviderSceneIdBound = 128;

    // Neither source issues a control character.
    internal static bool IsBoundedSceneId(string providerSceneId)
        => !string.IsNullOrWhiteSpace(providerSceneId)
            && providerSceneId.Length <= ProviderSceneIdBound
            && !providerSceneId.Any(char.IsControl)
            && providerSceneId.Trim().Length == providerSceneId.Length;
}
