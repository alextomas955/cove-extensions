using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using GeneratedClient = Whisparr5.Net.Client;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

/// <summary>
/// One Whisparr, bound to its address and key. No member takes an address, a path or a verb, so a
/// call site can compose no request of its own.
/// </summary>
/// <remarks>
/// Only <see cref="SearchMonitoredAsync"/>, <see cref="SearchScenesAsync"/> and <see
/// cref="DownloadReleaseAsync"/> can make Whisparr download. Every add and refresh turns the search off in
/// its own body. Requests that act are sent once, because a second search is a second download.
/// </remarks>
// Requests go through the generated Whisparr client, except those composed by hand onto the routes
// below. All of them go through the transport, so the same bounds apply.
internal sealed partial class WhisparrInstance(
    WhisparrBinding binding,
    WhisparrTransport transport,
    ILogger log)
{
    internal WhisparrBinding Binding => binding;

    internal TimeProvider Clock => transport.Clock;

    // Relative, so they compose onto a base address with a path of its own, such as a reverse-proxy
    // subpath.
    internal const string ExclusionsPath = "api/v5/exclusions";
    internal const string ScenePath = "api/v5/movie";
    private const string StudioPath = "api/v5/studio";
    internal const string NotificationPath = "api/v5/notification";
    private const string FilesystemPath = "api/v5/filesystem";

    // What a request was about, as the log says it.
    private const string Entities = "a scene, studio or performer";
    private const string TrackingAdd = "the add of a studio or performer";
    private const string Exclusions = "its exclusion list";
    private const string CommandList = "its command list";
    private const string Queue = "its queue";
    private const string Settings = "its settings";
    private const string Indexers = "its indexers";
    private const string Connections = "its list of connections";

    // Newest-first is the only order a walk that stops at a stored position can read.
    private const string NewestFirstSortKey = "date";

    // The generated client escapes the identifier as one path segment, so one carrying a separator
    // names no other route.
    private static string Named(string foreignId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(foreignId);
        return foreignId;
    }

    // Sent on the route of another kind, a request would read or change an entity nobody named.
    private static ArgumentOutOfRangeException NoRouteFor(WhisparrEntityKind kind)
        => new(nameof(kind), kind, "Whisparr has no route for this kind of entity.");

    /// <summary>Whisparr's own root folders. An import event does not carry them.</summary>
    public async Task<WhisparrAnswer<IReadOnlyList<OfferedRootFolder>>> ReadRootFoldersAsync(CancellationToken ct)
        => (await GeneratedReadAsync(
                (WhisparrApi.RootFolderApi api) => api.GetRootfolderAsync(ct), ct, about: "its root folders")
                .ConfigureAwait(false))
            .Read(OfferedRootFolder.ListIn);

    public async Task<WhisparrAnswer<OfferedQualityProfiles>> ReadQualityProfilesAsync(CancellationToken ct)
        => (await GeneratedReadAsync(
                (WhisparrApi.QualityProfileApi api) => api.GetQualityprofileAsync(ct),
                ct,
                about: "its quality profiles")
                .ConfigureAwait(false))
            .Read(QualityProfileProjector.ListIn);

    public async Task<WhisparrAnswer<WhisparrStatusDocument>> ReadStatusAsync(CancellationToken ct)
        => (await GeneratedReadAsync(
                (WhisparrApi.SystemApi api) => api.GetSystemStatusAsync(ct),
                ct,
                lost: () => LogLevel.Debug,
                about: "its version")
                .ConfigureAwait(false))
            .Read(WhisparrStatusDocument.Parse);

    public async Task<WhisparrAnswer<IReadOnlyList<WhisparrHealthMessage>>> ReadHealthAsync(CancellationToken ct)
        => (await GeneratedReadAsync(
                (WhisparrApi.HealthApi api) => api.GetHealthAsync(ct), ct, about: "its health messages")
                .ConfigureAwait(false))
            .Read(HealthProjector.Messages);

    /// <summary>
    /// One page of Whisparr's import history, counted from one. Newest first is asked for and not
    /// relied on: a caller reads the page's own order and refuses one it cannot walk.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="page"/> or <paramref name="pageSize"/> is below one.
    /// </exception>
    public async Task<WhisparrAnswer<IReadOnlyList<HistoryRecord>>> ReadHistoryAsync(
        int page, int pageSize, LogLevel lost, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        var answered = await GeneratedReadAsync(
            (WhisparrApi.HistoryApi api) => api.GetHistoryAsync(
                page: page,
                pageSize: pageSize,
                sortKey: NewestFirstSortKey,
                sortDirection: Whisparr5.Net.Model.SortDirection.Descending,
                includeMovie: true,
                cancellationToken: ct),
            ct,
            lost: () => lost,
            about: "its import history").ConfigureAwait(false);
        return answered.Read(HistoryProjector.PageIn);
    }

    // A failed request is an answer of its own, logged once through lost. A caller's own
    // cancellation is still thrown.
    private static async Task<WhisparrAnswer<T>> ContainedAsync<T>(
        Func<Task<WhisparrAnswer<T>>> send, Action<string> lost, CancellationToken ct)
    {
        try
        {
            return await send().ConfigureAwait(false);
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            lost(WhisparrSyncLog.Classify(failure));
            return new WhisparrAnswer<T>(WhisparrOutcome.NoAnswer, null, default);
        }
    }

    // about says in the log what the request was about, in words that name no scene and no path.
    private Action<string> RequestLost(string about, Func<LogLevel>? level = null)
        => failure =>
        {
            var chosen = level?.Invoke() ?? LogLevel.Warning;
            WhisparrSyncLog.NoUsableAnswer(log, chosen, about, binding.BaseAddress.Host, failure);
        };

    private Task<WhisparrAnswer<string>> GeneratedReadAsync<TApi, TResponse>(
        Func<TApi, Task<TResponse>> call,
        CancellationToken ct,
        TimeSpan? budget = null,
        Func<LogLevel>? lost = null,
        string about = Entities)
        where TApi : class
        where TResponse : GeneratedClient.IApiResponse
        => ContainedAsync(
            () => WhisparrTransport.ReadAsync(() => transport.GeneratedSendAsync(
                binding, budget ?? WhisparrTransport.RequestTimeout, call)),
            RequestLost(about, lost),
            ct);

    // Sent once, for the reason GeneratedSendAsync gives.
    private Task<WhisparrAnswer<string>> ActAsync(
        HttpMethod method, string path, JsonNode body, string about, CancellationToken ct)
        => ContainedAsync(
            () => transport.SendAsync(
                binding, method, path, body, WhisparrTransport.RequestTimeout, ct),
            RequestLost(about),
            ct);

    // Sent once: a second attempt after an answer that did not arrive would act twice, and a second
    // search is a second download.
    private Task<WhisparrAnswer<string>> GeneratedSendAsync<TApi, TResponse>(
        Func<TApi, Task<TResponse>> call,
        CancellationToken ct,
        TimeSpan? budget = null,
        string about = Entities)
        where TApi : class
        where TResponse : GeneratedClient.IApiResponse
        => ContainedAsync(
            () => transport.GeneratedSendAsync(
                binding, budget ?? WhisparrTransport.RequestTimeout, call),
            RequestLost(about),
            ct);

    // The searches go through this send too, so an attempt count added here would cover the
    // requests that download.
    private Task<WhisparrAnswer<string>> GeneratedCommandAsync(
        (string Name, JsonObject Payload) command, CancellationToken ct)
        => GeneratedSendAsync(
            (WhisparrApi.CommandApi api) => api.SendCommandAsync(command.Name, command.Payload, ct), ct);

    private Task<WhisparrAnswer<TRead>> RowsAsync<TRead>(
        string path,
        Func<IAsyncEnumerable<JsonObject>, Task<TRead>> read,
        Action<string> notRead,
        CancellationToken ct)
        => RowsAsync(path, WhisparrPayloadReader.RowsIn, read, notRead, WhisparrTransport.RequestTimeout, ct);

    // Read row by row as it arrives. notRead logs why no rows came.
    private Task<WhisparrAnswer<TRead>> RowsAsync<TRead>(
        string path,
        Func<Stream, CancellationToken, IAsyncEnumerable<JsonObject>> rowsIn,
        Func<IAsyncEnumerable<JsonObject>, Task<TRead>> read,
        Action<string> notRead,
        TimeSpan budget,
        CancellationToken ct)
    {
        return ContainedAsync(
            () => WhisparrTransport.ReadAsync(
                () => transport.StreamAsync(binding, path, budget, ReadRowsAsync, ct)),
            notRead,
            ct);

        async Task<WhisparrAnswer<TRead>> ReadRowsAsync(HttpResponseMessage response, CancellationToken token)
        {
            var status = (int)response.StatusCode;
            if (!response.IsSuccessStatusCode)
            {
                notRead($"answered {status}");
                return new WhisparrAnswer<TRead>(WhisparrAnswer.OutcomeOf(status), status, default);
            }

            try
            {
                var rows = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                return new WhisparrAnswer<TRead>(
                    WhisparrOutcome.Accepted,
                    status,
                    await read(rowsIn(rows, token)).ConfigureAwait(false));
            }
            catch (JsonException failure)
            {
                notRead(WhisparrSyncLog.Classify(failure));
                return new WhisparrAnswer<TRead>(WhisparrOutcome.Unreadable, status, default);
            }
        }
    }
}
