using WhisparrSync.Contracts;

namespace WhisparrSync.Api;

/// <summary>What the routes read from a request, and the bounds they hold it to.</summary>
internal static class RouteInput
{
    internal const int MissingPerPage = 40;

    // Every scene on a page can cost a queue row, a cover read at the source and, once selected, a
    // request to the instance.
    internal const int MaxMissingPerPage = 100;

    internal static string? Blank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value;

    // The parse succeeds for an integer that names no member, and every arm reading a kind throws
    // for one it cannot express, so IsDefined is checked too. Without it, route input reaches a
    // throw inside a handler whose declared results hold no failure.
    internal static bool TryReadKind<TKind>(string named, out TKind kind)
        where TKind : struct, Enum
        => Enum.TryParse(named, ignoreCase: true, out kind) && Enum.IsDefined(kind);

    internal static bool TryReadEntity(EntityRoute route, out WhisparrEntityKind entityKind)
        => TryReadKind(route.Kind, out entityKind) && route.CoveId > 0;

    // The identifier is the one value on this surface a caller names, so it is bounded before it
    // reaches a request. Both providers issue identifiers far inside this bound: a UUID and a
    // decimal integer.
    private const int ProviderSceneIdBound = 128;

    // A control character would reach a JSON body and a header-shaped answer's parser, and neither
    // provider issues one, so the bound is on the shape rather than on either provider's spelling.
    internal static bool IsBoundedSceneId(string providerSceneId)
        => !string.IsNullOrWhiteSpace(providerSceneId)
            && providerSceneId.Length <= ProviderSceneIdBound
            && !providerSceneId.Any(char.IsControl)
            && providerSceneId.Trim().Length == providerSceneId.Length;
}
