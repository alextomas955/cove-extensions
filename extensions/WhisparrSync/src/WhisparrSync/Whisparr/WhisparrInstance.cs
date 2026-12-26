using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using GeneratedClient = Whisparr5.Net.Client;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

/// <summary>One Whisparr instance, bound to the address and key it answers on.</summary>
/// <remarks>
/// No member takes an address or a key, so a read cannot name a different instance from the write
/// after it. No member takes a caller-supplied path and none takes an HTTP verb, so no call site can
/// compose a request of its own.
/// <para>
/// Two members can make the instance download: <see cref="SearchMonitoredAsync"/> and
/// <see cref="SearchScenesAsync"/>. No other member issues a search, and every add and refresh
/// composes its own acquisition-suppressing flags. The two search members are sent once and never
/// re-issued, because a second search is a second download.
/// </para>
/// <para>
/// The status read is not here: a connection test runs it before any binding exists, so it lives on
/// the transport.
/// </para>
/// </remarks>
// Presence here is a scene add, and a studio or performer the scene names arrives as a side effect
// of one. Requests go through the generated Whisparr client, except the verbs hand-composed onto the
// routes below and sent through the transport, so the same bounds apply.
internal sealed partial class WhisparrInstance(
    WhisparrBinding binding,
    WhisparrTransport transport,
    ILogger log)
{
    internal WhisparrBinding Binding => binding;

    // Relative, so they compose onto a base address carrying a URL base (a reverse-proxy subpath).
    internal const string ExclusionsPath = "api/v5/exclusions";
    internal const string ScenePath = "api/v5/movie";
    internal const string NotificationPath = "api/v5/notification";
    private const string FilesystemPath = "api/v5/filesystem";

    // What a request was about, as the log says it.
    private const string Entities = "a scene, studio or performer";
    private const string TrackingAdd = "the add of a studio or performer";
    private const string Exclusions = "its exclusion list";
    private const string CommandList = "its command list";
    private const string Queue = "its queue";
    private const string Settings = "its settings";
    private const string Connections = "its list of connections";

    // Newest-first is the only order a walk that stops at a stored position can read, so the order
    // belongs to the verb rather than to a call.
    private const string NewestFirstSortKey = "date";

    // The identifier comes from a stored identity row rather than from a caller. The generated client
    // escapes it as one path segment, so a value carrying a separator names no other route.
    private static string Named(string foreignId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(foreignId);
        return foreignId;
    }

    // Sent on the route of another kind, a request would read or change an entity nobody named.
    private static ArgumentOutOfRangeException NoRouteFor(WhisparrEntityKind kind)
        => new(nameof(kind), kind, "Whisparr has no route for this kind of entity.");

    /// <summary>Reads the library roots the instance reports for itself.</summary>
    /// <remarks>
    /// The instance's own root folders are not carried on the import event it sends, so a consumer
    /// resolving a reported file path against its root has no other source for them.
    /// </remarks>
    public async Task<WhisparrAnswer<IReadOnlyList<OfferedRootFolder>>> ReadRootFoldersAsync(CancellationToken ct)
        => (await GeneratedReadAsync(
                (WhisparrApi.RootFolderApi api) => api.GetRootfolderAsync(ct), ct, about: "its root folders")
                .ConfigureAwait(false))
            .Read(OfferedRootFolder.ListIn);

    /// <summary>Reads which metadata source the instance identifies scenes by.</summary>
    /// <remarks>
    /// An instance reads its scenes from exactly one source, and a scene's foreign id is the
    /// identifier that source issued. The answer says whether that choice is locked: until it is, the
    /// instance's owner can still change it. A source this product does not read is an answer that
    /// could not be read.
    /// </remarks>
    /// <param name="lost">Asked for the level only where the read brought no answer.</param>
    /// <param name="ct">Cancels the read.</param>
    public async Task<WhisparrAnswer<StatedMetadataSource>> ReadMetadataSourceAsync(
        Func<LogLevel> lost, CancellationToken ct)
        => (await GeneratedReadAsync(
                (WhisparrApi.MetadataSourceApi api) => api.GetConfigMetadatasourceAsync(ct),
                ct,
                lost: lost,
                about: "its metadata source")
                .ConfigureAwait(false))
            .Read(WhisparrSettingsProjector.SourceIn);

    /// <summary>Reads the instance's whole general settings resource.</summary>
    /// <remarks>
    /// A read, for the setup check's Monitor New Items reading. Like the naming resource, the route
    /// replaces what it is sent. Nothing writes this one back.
    /// </remarks>
    public async Task<WhisparrAnswer<bool?>> ReadHostSettingsAsync(CancellationToken ct)
        => (await GeneratedReadAsync(
                (WhisparrApi.HostConfigApi api) => api.GetConfigHostAsync(ct), ct, about: Settings)
                .ConfigureAwait(false))
            .Read(WhisparrSettingsProjector.MonitorsNewItems);

    /// <summary>Reads the quality profiles the instance offers.</summary>
    /// <remarks>
    /// An add cannot be composed without one, and which profiles exist is the instance's own.
    /// </remarks>
    public async Task<WhisparrAnswer<OfferedQualityProfiles>> ReadQualityProfilesAsync(CancellationToken ct)
        => (await GeneratedReadAsync(
                (WhisparrApi.QualityProfileApi api) => api.GetQualityprofileAsync(ct),
                ct,
                about: "its quality profiles")
                .ConfigureAwait(false))
            .Read(QualityProfileProjector.ListIn);

    /// <summary>Reads the instance's own health check messages.</summary>
    public async Task<WhisparrAnswer<IReadOnlyList<WhisparrHealthMessage>>> ReadHealthAsync(CancellationToken ct)
        => (await GeneratedReadAsync(
                (WhisparrApi.HealthApi api) => api.GetHealthAsync(ct), ct, about: "its health messages")
                .ConfigureAwait(false))
            .Read(HealthProjector.Messages);

    /// <summary>Reads the instance's queue counts, one object however long the queue is.</summary>
    public async Task<WhisparrAnswer<int?>> ReadQueueStatusAsync(CancellationToken ct)
        => (await GeneratedReadAsync(
                (WhisparrApi.QueueStatusApi api) => api.GetQueueStatusAsync(ct),
                ct,
                about: "the length of its queue")
                .ConfigureAwait(false))
            .Read(QueueProjector.CountIn);

    /// <summary>
    /// Reads one page of the instance's import history, with each record's own metadata entity.
    /// </summary>
    /// <remarks>
    /// The newest-first order is asked for and not relied on: a caller reads the page's own order and
    /// refuses one it cannot walk. Pages count from one.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="page"/> or <paramref name="pageSize"/> is below one.
    /// </exception>
    public async Task<WhisparrAnswer<HistoryPage>> ReadHistoryAsync(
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

    /// <summary>Reads the command <paramref name="commandId"/> names back off the instance.</summary>
    /// <remarks>
    /// Establishes that the instance holds the command and nothing about anything being downloaded.
    /// The identifier comes off the answer to the post rather than from a caller. The value is the
    /// identifier the answer names. The status a command just posted reports is not read: which value
    /// that is on a given build is not measured.
    /// </remarks>
    public async Task<WhisparrAnswer<int?>> ReadCommandAsync(int commandId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(commandId, 1);

        var answered = await GeneratedReadAsync(
            (WhisparrApi.CommandApi api) => api.GetCommandByIdAsync(commandId, ct), ct).ConfigureAwait(false);
        return answered.Read(CommandIdIn);
    }

    // Null where the answer names no command, which is the instance naming nothing that could be asked
    // about afterwards.
    private static int? CommandIdIn(string body)
        => WhisparrPayloadReader.ObjectIn(body) is { } command ? WhisparrPayloadReader.PositiveId(command) : null;

    // No failure of a request is thrown from here: one that brought no whole answer is an answer of its
    // own, logged once through lost. A caller's own cancellation is still thrown.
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

    // A hand-composed write, sent once for the reason GeneratedSendAsync gives.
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

    // Every instance-side action goes through the one command route. The searches reach it through
    // this send too, so an attempt count added here would cover the requests that download.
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

    // A list read row by row as it arrives, so its length costs nothing here. notRead logs why no rows
    // came.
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
