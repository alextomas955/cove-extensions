using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum HealthReadOutcome
{
    Read,

    NoInstanceConnected,

    /// <summary>Whisparr was asked and no readable answer arrived.</summary>
    DidNotReachWhisparr,
}

/// <summary>Whisparr's own levels.</summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum WhisparrHealthLevel
{
    Notice,

    Warning,

    Error,
}

/// <summary>
/// <c>Message</c> is Whisparr's sentence as it sent it. <c>WikiUrl</c> is null where it linked no
/// page. Both are null for a caller who may not read files.
/// </summary>
public sealed record WhisparrHealthMessage(
    WhisparrHealthLevel Level, string? Message, string? WikiUrl);

public sealed record WhisparrHealthView(
    HealthReadOutcome Outcome, IReadOnlyList<WhisparrHealthMessage> Messages);
