using System.Text.Json;
using Cove.Plugins;
using Renamer.Contracts;

namespace Renamer.Jobs;

/// <summary>The counts of the latest whole-library scan and the latest whole-library rename.</summary>
/// <remarks>
/// The serializer options carry no converter: each enum type declares its own, and one on the options
/// would outrank it.
/// </remarks>
internal sealed class RunSummaryStore(IExtensionStore store)
{
    // The fixed store key the whole-library scan's bounded aggregate lives under. One value, the
    // latest scan's, carrying the run id and owner key the readback matches on.
    internal const string ScanKey = "last-scan-summary";

    // The fixed store key the last whole-library rename's per-kind counts live under, on the same terms.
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

    // Reads back the latest run stored under key, or null when it is not runId or was not started by
    // the caller ownerKey names. Only the latest run is kept, so a caller whose run was replaced reads
    // null rather than another run's figures.
    //
    // The owner match is what keeps the figures honest. A run authorizes every candidate against the
    // principal that started it, so the figures describe that principal's reach: two callers holding
    // videos.read can still be granted different videos, and a kind filter alone cannot tell them apart.
    //
    // A blob that will not parse, or one stamped with an unrecognised schema version, reads as "no run
    // yet", so a future shape change costs the user one more run and not a 500.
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
