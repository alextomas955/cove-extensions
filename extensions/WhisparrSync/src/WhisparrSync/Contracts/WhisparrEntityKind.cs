using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

/// <summary>
/// Whisparr identifies each kind in a namespace of its own, so the same identifier can name one of
/// each.
/// </summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum WhisparrEntityKind
{
    Studio,
    Performer,
}
