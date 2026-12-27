using System.Collections;
using System.Reflection;
using System.Text.Json;
using Cove.Plugins;
using Microsoft.Extensions.Logging;

namespace Cove.Extensions.Shared;

/// <summary>Stores an extension's options as one JSON value under <see cref="Key"/>.</summary>
/// <param name="normalize">
/// Runs on every load, after <c>null</c> members are restored, to replace a stored value the model
/// cannot honor.
/// </param>
public class ExtensionOptionsStore<TOptions>(
    IExtensionStore store,
    JsonSerializerOptions jsonOptions,
    Func<TOptions> defaultFactory,
    ILogger logger,
    Func<TOptions, TOptions>? normalize = null)
    where TOptions : class
{
    /// <summary>
    /// Public for a conversion of an older shape, which has to read the raw value: <see cref="LoadAsync"/>
    /// answers defaults for a value it cannot bind.
    /// </summary>
    public const string Key = "options";

    /// <summary>The stored options, or the defaults when nothing is stored or the value cannot be read.</summary>
    public async Task<TOptions> LoadAsync(CancellationToken ct = default)
        => (await LoadReportedAsync(ct)).Options;

    /// <summary>
    /// <c>Bound</c> is false when a stored value could not be read. A caller that then saves writes the
    /// defaults over the user's settings.
    /// </summary>
    public async Task<(TOptions Options, bool Bound)> LoadReportedAsync(
        CancellationToken ct = default)
    {
        var json = await store.GetAsync(Key, ct);
        if (string.IsNullOrWhiteSpace(json))
        {
            return (defaultFactory(), true);
        }

        try
        {
            var loaded = JsonSerializer.Deserialize<TOptions>(json, jsonOptions);
            if (loaded is null)
            {
                return (defaultFactory(), false);
            }

            return (Repair(loaded), true);
        }
        catch (JsonException ex)
        {
            // The user's settings are discarded here, and nothing else shows it. The value itself is never logged.
            ExtensionOptionsStoreLog.StoredOptionsDiscarded(logger, typeof(TOptions).Name, ex);
            return (defaultFactory(), false);
        }
    }

    /// <summary>Gives options from elsewhere, such as a request body, the repair a stored value gets.</summary>
    public TOptions Repair(TOptions bound)
    {
        RestoreDeclaredNonNull(bound, defaultFactory(), new NullabilityInfoContext());
        return normalize is null ? bound : normalize(bound);
    }

    public async Task SaveAsync(TOptions options, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(options, jsonOptions);
        await store.SetAsync(Key, json, ct);
    }

    // A stored null replaces a property's initial value, and the first use would throw. Only members declared
    // non-nullable get their default back, because null is a real value for the others.
    private static void RestoreDeclaredNonNull(object loaded, object defaults, NullabilityInfoContext nullability)
    {
        if (loaded.GetType() != defaults.GetType())
        {
            return;
        }

        foreach (var property in loaded.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length > 0 || property.GetMethod is null)
            {
                continue;
            }

            var fallback = property.GetValue(defaults);
            if (fallback is not null)
            {
                RepairMember(loaded, property, fallback, nullability);
            }
        }
    }

    private static void RepairMember(
        object loaded, PropertyInfo property, object fallback, NullabilityInfoContext nullability)
    {
        var value = property.GetValue(loaded);
        if (value is null)
        {
            if (property.CanWrite && nullability.Create(property).ReadState == NullabilityState.NotNull)
            {
                property.SetValue(loaded, fallback);
            }

            return;
        }

        if (IsNestedOptions(property.PropertyType))
        {
            RestoreDeclaredNonNull(value, fallback, nullability);
            return;
        }

        DropDeclaredNonNullEntries(value, nullability.Create(property));
    }

    // An entry has no default to restore, so it is dropped.
    private static void DropDeclaredNonNullEntries(object value, NullabilityInfo info)
    {
        if (value is IDictionary map)
        {
            // The value is the second type argument.
            if (DeclaredNonNull(info, index: 1))
            {
                DropNullValues(map);
            }

            return;
        }

        // An array cannot be shortened in place, and no options model holds one.
        if (value is IList { IsReadOnly: false, IsFixedSize: false } list && DeclaredNonNull(info, index: 0))
        {
            DropNullItems(list);
        }
    }

    private static bool DeclaredNonNull(NullabilityInfo info, int index)
        => info.GenericTypeArguments.Length > index
            && info.GenericTypeArguments[index].ReadState == NullabilityState.NotNull;

    private static void DropNullValues(IDictionary map)
    {
        var nullKeys = map.Keys.Cast<object>().Where(key => map[key] is null).ToList();
        foreach (var key in nullKeys)
        {
            map.Remove(key);
        }
    }

    private static void DropNullItems(IList list)
    {
        for (int i = list.Count - 1; i >= 0; i--)
        {
            if (list[i] is null)
            {
                list.RemoveAt(i);
            }
        }
    }

    private static bool IsNestedOptions(Type type)
        => type.IsClass && type != typeof(string) && !typeof(IEnumerable).IsAssignableFrom(type);
}

// The generator cannot emit a log method into a generic class.
internal static partial class ExtensionOptionsStoreLog
{
    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Warning,
        Message = "[options] the stored {Options} blob could not be read and DEFAULTS were used instead; "
            + "every configured setting will read as unset until it is saved again")]
    public static partial void StoredOptionsDiscarded(ILogger logger, string options, Exception ex);
}
