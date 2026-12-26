using WhisparrSync.Contracts;

namespace WhisparrSync.Refusals;

// Why something was not done. LibraryPath is the library path, as the instance sees it, that has no
// root folder of the instance in it, and is null for every other kind.
internal readonly record struct Refusal(MonitorRefusalKind Kind, string? LibraryPath = null)
{
    public static implicit operator Refusal(MonitorRefusalKind kind) => new(kind);
}
