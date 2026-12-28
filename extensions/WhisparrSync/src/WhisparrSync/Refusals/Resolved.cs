using WhisparrSync.Contracts;

namespace WhisparrSync.Refusals;

// Exactly one of the two is stated.
internal readonly record struct Resolved<T>(T? Value, Refusal Refusal)
{
    public static implicit operator Resolved<T>(T value) => new(value, RefusalKind.None);

    public static implicit operator Resolved<T>(Refusal refusal) => new(default, refusal);

    public static implicit operator Resolved<T>(RefusalKind refusal) => new(default, refusal);
}
