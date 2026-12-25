using System.Globalization;
using System.Text.Json;
using WhisparrSync.Contracts;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

// The scenes this instance has been told never to acquire. A batch reads the whole list, consumed
// row by row and dropped. One scene is asked for by its identifier.
internal sealed partial class WhisparrInstance
{
    private static readonly JsonSerializerOptions ExclusionRowShape = new(JsonSerializerDefaults.Web);

    // The members of an exclusion row that are read, declared with no others so a row costs one
    // small object dropped before the next. The id is the row's own, which the removing route
    // addresses; the foreign id is the scene's.
    private sealed record ExclusionRow(int Id, string? ForeignId, string? Reason);

    // The reasons Whisparr writes on the row it makes when it turns down a scene for its release date.
    private static bool IsDateGate(string? reason)
        => reason is "studioAfterDate" or "performerAfterDate";

    public Task<WhisparrResponse> AddSceneExclusionAsync(
        string foreignId, string? title, CancellationToken ct)
        => GeneratedSendAsync(
            api => api.Api<WhisparrApi.IImportListExclusionApi>().PostExclusionsAsync(
                WhisparrBodyProjector.SceneExclusion(Named(foreignId), title), ct));

    public Task<WhisparrResponse> TakeOverSceneExclusionAsync(
        int exclusionId, string foreignId, string? title, CancellationToken ct)
        => GeneratedSendAsync(
            api => api.Api<WhisparrApi.IImportListExclusionApi>().PutExclusionsByIdAsync(
                exclusionId.ToString(CultureInfo.InvariantCulture),
                WhisparrBodyProjector.PersonsSceneExclusion(exclusionId, Named(foreignId), title),
                ct));

    public Task<WhisparrResponse> RemoveSceneExclusionAsync(int exclusionId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(exclusionId, 1);

        return GeneratedSendAsync(
            api => api.Api<WhisparrApi.IImportListExclusionApi>().DeleteExclusionsByIdAsync(exclusionId, ct));
    }

    // Each row is reduced to one question, so what this holds is the caller's set and never the
    // instance's. No row cap: one would stop part way and report the rest as not excluded, with
    // nothing saying so.
    public async Task<SceneExclusionReading> ReduceExclusionsAsync(
        IReadOnlyCollection<string> providerSceneIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(providerSceneIds);

        var asked = WhisparrPayloadReader.CallerSpellings(providerSceneIds);

        var excluded = new HashSet<string>(StringComparer.Ordinal);
        if (asked.Count == 0)
        {
            return SceneExclusionReading.Naming(excluded);
        }

        // The rows named before a read stopped are accurate and the rest were never seen, so what
        // was gathered is answered under the statement that the list was not read whole. A caller
        // deciding a scene is not excluded needs the whole list to have arrived.
        var (read, status) = await OverExclusionRowsAsync(
            row =>
            {
                if (row.ForeignId is { Length: > 0 } named
                    && asked.TryGetValue(named, out var asAsked))
                {
                    excluded.Add(asAsked);
                }
            },
            ct).ConfigureAwait(false);

        return read
            ? SceneExclusionReading.Naming(excluded)
            : SceneExclusionReading.DidNotComplete with { StatusCode = status };
    }

    // The instance filters this route on the stash id key, matched exactly against each row's
    // foreign id in whichever source it reads, and answers a one-row array or an empty one. Its own
    // exclusion check matches exactly too, so no other spelling would stop an add.
    public async Task<SceneExclusionLookup> FindSceneExclusionAsync(
        string foreignId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(foreignId);

        var answered = await GeneratedReadAsync(
                api => api.Api<WhisparrApi.IImportListExclusionApi>().GetExclusionsAsync(
                    stashId: Named(foreignId), cancellationToken: ct))
            .ConfigureAwait(false);

        if (answered.Outcome() is not MonitorRefusalKind.None)
        {
            WhisparrSyncLog.ExclusionsReadContained(
                log, $"answered {answered.StatusCode}", binding.BaseAddress.Host);
            return SceneExclusionLookup.DidNotComplete;
        }

        List<ExclusionRow?>? rows;
        try
        {
            rows = JsonSerializer.Deserialize<List<ExclusionRow?>>(answered.Body, ExclusionRowShape);
        }
        catch (JsonException failure)
        {
            WhisparrSyncLog.ExclusionsReadContained(
                log, WhisparrSyncLog.Classify(failure), binding.BaseAddress.Host);
            return SceneExclusionLookup.DidNotComplete;
        }

        // A non-positive identifier is no address the removing route could take.
        return rows?.FirstOrDefault(row => row is { Id: >= 1 }) is { } row
            ? SceneExclusionLookup.At(row.Id, IsDateGate(row.Reason))
            : SceneExclusionLookup.NamesNoExclusion;
    }

    // Reads the whole exclusion list row by row, and answers whether a whole answer arrived and
    // could be read, beside the status it carried. The status is null where no whole answer arrived.
    //
    // The whole list is read: the reduce asks about a batch of identifiers at once, which no single
    // filter value on the route expresses. The answer is read as it arrives and each row is dropped
    // before the next, so nothing here grows with what the instance holds.
    private async Task<(bool Read, int? Status)> OverExclusionRowsAsync(
        Action<ExclusionRow> visit, CancellationToken ct)
    {
        int? status = null;
        try
        {
            var read = await transport
                .StreamAsync(
                    binding.BaseAddress,
                    binding.ApiKey,
                    ExclusionsPath,
                    WhisparrTransport.RequestTimeout,
                    (response, token) =>
                    {
                        status = (int)response.StatusCode;
                        return VisitRowsAsync(response, visit, token);
                    },
                    ct)
                .ConfigureAwait(false);
            return (read, status);
        }
        catch (Exception failure)
            when (failure is JsonException || OutboundFailure.Contained(failure, ct))
        {
            WhisparrSyncLog.ExclusionsReadContained(
                log, WhisparrSyncLog.Classify(failure), binding.BaseAddress.Host);
            return (false, failure is JsonException ? status : null);
        }
    }

    private async Task<bool> VisitRowsAsync(
        HttpResponseMessage response, Action<ExclusionRow> visit, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            WhisparrSyncLog.ExclusionsReadContained(
                log,
                $"answered {(int)response.StatusCode}",
                binding.BaseAddress.Host);
            return false;
        }

        var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            var rows = JsonSerializer.DeserializeAsyncEnumerable<ExclusionRow>(
                stream, ExclusionRowShape, ct);

            await foreach (var row in rows.ConfigureAwait(false))
            {
                if (row is not null)
                {
                    visit(row);
                }
            }
        }

        return true;
    }
}
