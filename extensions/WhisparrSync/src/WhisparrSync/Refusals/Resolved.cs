using WhisparrSync.Contracts;

namespace WhisparrSync.Refusals;

// What was asked for, or why there is none. Exactly one of the two is stated.
internal readonly record struct Resolved<T>(T? Value, Refusal Refusal)
    where T : class
{
    public static implicit operator Resolved<T>(T value) => new(value, MonitorRefusalKind.None);

    public static implicit operator Resolved<T>(Refusal refusal) => new(null, refusal);

    public static implicit operator Resolved<T>(MonitorRefusalKind refusal) => new(null, refusal);
}
