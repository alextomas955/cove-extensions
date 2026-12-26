using WhisparrSync.Contracts;

namespace WhisparrSync.Monitoring;

/// <summary>The identifier one entity is known by in a metadata source's namespace, or why it has none.</summary>
/// <param name="ForeignId">The identifier to name the entity by, or null on a refusal.</param>
/// <param name="Refusal">Why there is none, or <see cref="MonitorRefusalKind.None"/>.</param>
internal sealed record IdentityResolution(string? ForeignId, MonitorRefusalKind Refusal)
{
    /// <summary>The entity carries no identifier in the namespace asked about.</summary>
    public static IdentityResolution Unmatched { get; } =
        new(null, MonitorRefusalKind.NoIdentityInThisNamespace);

    /// <summary>
    /// The entity carries several different identifiers in the namespace asked about.
    /// </summary>
    /// <remarks>
    /// Answered instead of one of them, because which entity the outbound request would name would
    /// depend on which row was read first.
    /// </remarks>
    public static IdentityResolution Ambiguous { get; } =
        new(null, MonitorRefusalKind.SeveralIdentitiesInThisNamespace);

    /// <summary>The entity is named by <paramref name="foreignId"/>.</summary>
    public static IdentityResolution At(string foreignId)
        => new(foreignId, MonitorRefusalKind.None);
}
