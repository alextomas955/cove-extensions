using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

/// <summary>A metadata source a scene's identity can be read from.</summary>
/// <remarks>
/// A connected instance reads its scenes from exactly one of these, and every identifier it holds was
/// issued by that one. An identifier from the other source names nothing on it.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum MetadataSource
{
    StashDb,
    ThePornDb,
}
