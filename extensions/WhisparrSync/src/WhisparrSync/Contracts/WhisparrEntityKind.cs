using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

/// <summary>Which kind of entity a monitor names.</summary>
/// <remarks>
/// The instance addresses each kind in a namespace of its own, so the kind is carried beside an
/// identifier rather than read out of one.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum WhisparrEntityKind
{
    Studio,
    Performer,
}
