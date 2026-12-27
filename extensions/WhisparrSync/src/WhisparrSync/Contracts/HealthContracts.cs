using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

/// <summary>Whether the instance's health messages were read.</summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum HealthReadOutcome
{
    /// <summary>The instance answered, and the messages are what it reports.</summary>
    Read,

    /// <summary>No instance is configured, so nothing was asked.</summary>
    NoInstanceConnected,

    /// <summary>The instance was asked and no readable answer arrived.</summary>
    DidNotReachWhisparr,
}

/// <summary>How serious one health message is, in the instance's own levels.</summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum WhisparrHealthLevel
{
    /// <summary>Information the instance shows without a problem behind it.</summary>
    Notice,

    /// <summary>Something the instance can work around.</summary>
    Warning,

    /// <summary>Something that stops part of the instance working.</summary>
    Error,
}

/// <summary>One message from the instance's own health checks.</summary>
/// <remarks>
/// <c>Message</c> is the instance's sentence as it sent it. <c>WikiUrl</c> is the page the instance
/// links the message to, and null where it named none.
/// </remarks>
public sealed record WhisparrHealthMessage(
    WhisparrHealthLevel Level, string Message, string? WikiUrl);

/// <summary>The instance's health messages, as the settings page lists them.</summary>
/// <remarks>
/// <c>Messages</c> is empty on every outcome but <see cref="HealthReadOutcome.Read"/>, and empty on
/// that one where the instance reports no problem. Its length is the number of health checks the
/// instance reports on, which does not grow with the library.
/// </remarks>
public sealed record WhisparrHealthView(
    HealthReadOutcome Outcome, IReadOnlyList<WhisparrHealthMessage> Messages);
