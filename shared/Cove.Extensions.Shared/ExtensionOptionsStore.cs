using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Cove.Plugins;
using Microsoft.Extensions.Logging;

namespace Cove.Extensions.Shared;

/// <summary>Stores an extension's options as one JSON value under <see cref="Key"/>.</summary>
/// <remarks>
/// A <c>null</c> for a reference-type member declared non-nullable leaves that member at its initial
/// value, at every depth, and a <c>null</c> item of a list or map declared without them is dropped. Two
/// members keep the <c>null</c>: one set through a constructor, and a <c>required</c> one, which has no
/// initial value. A <c>null</c> for a number, enum, bool or date makes the whole value unreadable.
/// </remarks>
/// <param name="normalize">
/// Runs on every load, after the <c>null</c> members are left out, to replace a stored value the model
/// cannot honor.
/// </param>
public class ExtensionOptionsStore<TOptions>(
    IExtensionStore store,
    JsonSerializerOptions jsonOptions,
    ILogger logger,
    Func<TOptions, TOptions>? normalize = null)
    where TOptions : class, new()
{
    private readonly JsonSerializerOptions _readOptions = NullTolerantReading.OptionsFrom(jsonOptions);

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
            return (new TOptions(), true);
        }

        try
        {
            var loaded = JsonSerializer.Deserialize<TOptions>(json, _readOptions);
            if (loaded is null)
            {
                return (new TOptions(), false);
            }

            return (Normalized(loaded), true);
        }
        catch (JsonException ex)
        {
            // The user's settings are discarded here, and nothing else shows it. The value itself is never logged.
            ExtensionOptionsStoreLog.StoredOptionsDiscarded(logger, typeof(TOptions).Name, ex);
            return (new TOptions(), false);
        }
    }

    /// <summary>Gives options from elsewhere, such as a request body, the repair a stored value gets.</summary>
    public TOptions Repair(TOptions bound)
        => Normalized(JsonSerializer.Deserialize<TOptions>(
            JsonSerializer.SerializeToUtf8Bytes(bound, jsonOptions), _readOptions)!);

    public async Task SaveAsync(TOptions options, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(options, jsonOptions);
        await store.SetAsync(Key, json, ct);
    }

    private TOptions Normalized(TOptions options) => normalize is null ? options : normalize(options);
}

internal static class NullTolerantReading
{
    // A serializer options object holds the metadata of every type it has read, and a store can be made for
    // each request.
    private static readonly ConditionalWeakTable<JsonSerializerOptions, JsonSerializerOptions> Copies = [];

    internal static JsonSerializerOptions OptionsFrom(JsonSerializerOptions jsonOptions)
        => Copies.GetValue(jsonOptions, static source => new JsonSerializerOptions(source)
        {
            TypeInfoResolver = (source.TypeInfoResolver ?? new DefaultJsonTypeInfoResolver())
                .WithAddedModifier(LeaveOutUndeclaredNulls),
        });

    private static void LeaveOutUndeclaredNulls(JsonTypeInfo type)
    {
        var nullability = new NullabilityInfoContext();
        foreach (var member in type.Properties)
        {
            if (member.Set is not { } set)
            {
                continue;
            }

            var keepsNull = member.IsSetNullable;
            var dropsNullItems = member.AttributeProvider is PropertyInfo property
                && nullability.Create(property).GenericTypeArguments is [.., { ReadState: NullabilityState.NotNull }];

            // Before the setter runs, because a model's own setter may read the value.
            member.Set = (owner, value) =>
            {
                if (value is null && !keepsNull)
                {
                    return;
                }

                if (dropsNullItems)
                {
                    DropNullItems(value);
                }

                set(owner, value);
            };
        }
    }

    // An array cannot be shortened in place, and no options model holds one.
    private static void DropNullItems(object? collection)
    {
        if (collection is IDictionary map)
        {
            foreach (var key in map.Keys.Cast<object>().Where(key => map[key] is null).ToList())
            {
                map.Remove(key);
            }
        }
        else if (collection is IList { IsReadOnly: false, IsFixedSize: false } list)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i] is null)
                {
                    list.RemoveAt(i);
                }
            }
        }
    }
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
