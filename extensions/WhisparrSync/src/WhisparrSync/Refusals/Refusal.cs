using WhisparrSync.Contracts;

namespace WhisparrSync.Refusals;

// Why something was not done. GoneQualityProfile names the quality profile that was chosen and that
// the instance no longer has. LibraryPath is the library path, as the instance sees it, that has no
// root folder of the instance in it. Each is null for every other kind.
internal readonly record struct Refusal(
    MonitorRefusalKind Kind, string? GoneQualityProfile = null, string? LibraryPath = null)
{
    public static implicit operator Refusal(MonitorRefusalKind kind) => new(kind);
}
