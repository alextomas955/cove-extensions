using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cove.Extensions.Shared;

/// <summary>
/// Declare it on the enum. A converter in <see cref="JsonSerializerOptions.Converters"/> overrides one on
/// the type. A number is refused, because it names no member.
/// </summary>
public sealed class CamelCaseStringEnumConverter()
    : JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
