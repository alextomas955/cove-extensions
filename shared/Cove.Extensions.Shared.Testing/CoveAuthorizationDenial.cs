using System.Text.Json.Serialization;

namespace Cove.Extensions.Shared.Testing;

/// <summary>The body Cove writes when it refuses a request before the extension's handler runs.</summary>
/// <remarks>
/// The media type is <c>application/json</c>. The extension's own refusal is an
/// <c>ExtensionProblemDetails</c>, and <see cref="Code"/> is the one member both have.
/// </remarks>
public sealed class CoveAuthorizationDenial
{
    /// <summary><c>UNAUTHORIZED</c> or <c>FORBIDDEN</c>.</summary>
    public required string Code { get; init; }

    /// <summary>Written with <c>UNAUTHORIZED</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Message { get; init; }

    /// <summary>The permissions the caller holds none of. Written with <c>FORBIDDEN</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Missing { get; init; }
}
