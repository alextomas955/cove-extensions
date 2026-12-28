using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

/// <summary>
/// Whisparr reads its scenes from exactly one of these. An identifier from the other source names
/// nothing on it.
/// </summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum MetadataSource
{
    StashDb,
    ThePornDb,
}
