using System.Globalization;
using System.Text.Json;

namespace WhisparrSync.Jobs;

// The host hands a job its parameters as a string-only map, and a decode runs inside the host's job
// runner, where a throw faults the job. So nothing here throws: a blank value reads as absent, and a
// value that cannot be read answers what an absent one does.
internal static class JobParameters
{
    internal static string? Read(IReadOnlyDictionary<string, string> parameters, string key)
        => parameters.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;

    // Null rather than the first member declared, so a run never acts on a value nobody named. The
    // parse succeeds for an integer naming no member, so IsDefined is checked too.
    internal static TEnum? Named<TEnum>(IReadOnlyDictionary<string, string> parameters, string key)
        where TEnum : struct, Enum
        => Enum.TryParse<TEnum>(Read(parameters, key), ignoreCase: true, out var named)
            && Enum.IsDefined(named)
                ? named
                : null;

    // Zero where the map carried no positive id.
    internal static int CoveId(IReadOnlyDictionary<string, string> parameters, string key)
        => int.TryParse(Read(parameters, key), CultureInfo.InvariantCulture, out var parsed) && parsed > 0
            ? parsed
            : 0;

    // A list crosses as JSON under one key. Unreadable JSON answers an empty list.
    internal static T[] ListIn<T>(IReadOnlyDictionary<string, string> parameters, string key)
    {
        if (Read(parameters, key) is not { } raw)
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<T[]>(raw) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
