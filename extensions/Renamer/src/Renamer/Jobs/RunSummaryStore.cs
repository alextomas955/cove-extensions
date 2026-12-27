using System.Text.Json;
using Cove.Plugins;
using Renamer.Contracts;

namespace Renamer.Jobs;

/// <summary>The totals of the latest library scan and the latest library rename.</summary>
/// <remarks>Add no enum converter to the serializer options: it would override the one on each type.</remarks>
internal sealed class RunSummaryStore(IExtensionStore store)
{
    internal const string ScanKey = "last-scan-summary";

    internal const string LibraryRenameKey = "last-library-rename-summary";

    internal Task SaveAsync(ScanSummary summary, CancellationToken ct)
        => store.SetAsync(ScanKey, JsonSerializer.Serialize(summary, JsonSerializerOptions.Web), ct);

    internal Task SaveAsync(LibraryRenameSummary summary, CancellationToken ct)
        => store.SetAsync(LibraryRenameKey, JsonSerializer.Serialize(summary, JsonSerializerOptions.Web), ct);

    internal Task<ScanSummary?> ReadScanAsync(string runId, string? ownerKey, CancellationToken ct)
        => ReadAsync<ScanSummary>(ScanKey, ScanSummary.CurrentSchemaVersion, runId, ownerKey, ct);

    internal Task<LibraryRenameSummary?> ReadLibraryRenameAsync(string runId, string? ownerKey, CancellationToken ct)
        => ReadAsync<LibraryRenameSummary>(
            LibraryRenameKey, LibraryRenameSummary.CurrentSchemaVersion, runId, ownerKey, ct);

    // Null when the latest run is not runId, or when another caller started it. The totals cover only what that
    // caller may see, so they are shown to nobody else. A stored value of an older shape also reads as no run.
    private async Task<T?> ReadAsync<T>(
        string key, int schemaVersion, string runId, string? ownerKey, CancellationToken ct)
        where T : class, IRunSummary
    {
        var json = await store.GetAsync(key, ct);
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        T? summary;
        try
        {
            summary = JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Web);
        }
        catch (JsonException)
        {
            return null;
        }

        return summary is not null
            && summary.SchemaVersion == schemaVersion
            && string.Equals(summary.RunId, runId, StringComparison.Ordinal)
            && string.Equals(summary.OwnerKey, ownerKey, StringComparison.Ordinal)
                ? summary
                : null;
    }
}
