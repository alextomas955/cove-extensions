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
    // Relative, so they compose onto a base address carrying a URL base (a reverse-proxy subpath).
    internal const string ExclusionsPath = "api/v5/exclusions";
    internal const string ScenePath = "api/v5/movie";
    internal const string NotificationPath = "api/v5/notification";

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

    private void NoUsableAnswer(string subject, string failure)
        => WhisparrSyncLog.NoUsableAnswer(log, LogLevel.Warning, subject, binding.BaseAddress.Host, failure);

    // Sent on the route of another kind, a request would read or change an entity nobody named.
    private static ArgumentOutOfRangeException NoRouteFor(WhisparrEntityKind kind)
        => new(nameof(kind), kind, "Whisparr has no route for this kind of entity.");

    /// <summary>Reads the library roots the instance reports for itself.</summary>
    /// <remarks>
    /// The instance's own root folders are not carried on the import event it sends, so a consumer
    /// resolving a reported file path against its root has no other source for them.
    /// </remarks>
    public Task<WhisparrResponse> ReadRootFoldersAsync(CancellationToken ct)
        => GeneratedReadAsync((WhisparrApi.RootFolderApi api) => api.GetRootfolderAsync(ct));

    /// <summary>Reads which metadata source the instance identifies scenes by.</summary>
    /// <remarks>
    /// An instance reads its scenes from exactly one source, and a scene's foreign id is the
    /// identifier that source issued. The answer says whether that choice is locked: until it is, the
    /// instance's owner can still change it.
    /// </remarks>
    public Task<WhisparrResponse> ReadMetadataSourceAsync(CancellationToken ct)
        => GeneratedReadAsync(
            (WhisparrApi.MetadataSourceApi api) => api.GetConfigMetadatasourceAsync(ct));

    /// <summary>Reads the instance's whole general settings resource.</summary>
    /// <remarks>
    /// A read, for the setup check's Monitor New Items reading. Like the naming resource, the route
    /// replaces what it is sent. Nothing writes this one back.
    /// </remarks>
    public Task<WhisparrResponse> ReadHostSettingsAsync(CancellationToken ct)
        => GeneratedReadAsync((WhisparrApi.HostConfigApi api) => api.GetConfigHostAsync(ct));

    /// <summary>Reads the quality profiles the instance offers.</summary>
    /// <remarks>
    /// An add cannot be composed without one, and which profiles exist is the instance's own.
    /// </remarks>
    public Task<WhisparrResponse> ReadQualityProfilesAsync(CancellationToken ct)
        => GeneratedReadAsync((WhisparrApi.QualityProfileApi api) => api.GetQualityprofileAsync(ct));

    /// <summary>Reads the instance's own health check messages.</summary>
    public Task<WhisparrResponse> ReadHealthAsync(CancellationToken ct)
        => GeneratedReadAsync((WhisparrApi.HealthApi api) => api.GetHealthAsync(ct));

    /// <summary>Reads the instance's queue counts, one object however long the queue is.</summary>
    public Task<WhisparrResponse> ReadQueueStatusAsync(CancellationToken ct)
        => GeneratedReadAsync((WhisparrApi.QueueStatusApi api) => api.GetQueueStatusAsync(ct));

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
    public Task<WhisparrResponse> ReadHistoryAsync(int page, int pageSize, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        return GeneratedReadAsync(
            (WhisparrApi.HistoryApi api) => api.GetHistoryAsync(
                page: page,
                pageSize: pageSize,
                sortKey: NewestFirstSortKey,
                sortDirection: Whisparr5.Net.Model.SortDirection.Descending,
                includeMovie: true,
                cancellationToken: ct));
    }

    /// <summary>Reads the command <paramref name="commandId"/> names back off the instance.</summary>
    /// <remarks>
    /// Establishes that the instance holds the command and nothing about anything being downloaded.
    /// The identifier comes off the answer to the post rather than from a caller.
    /// </remarks>
    public Task<WhisparrResponse> ReadCommandAsync(int commandId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(commandId, 1);

        return GeneratedReadAsync(
            (WhisparrApi.CommandApi api) => api.GetCommandByIdAsync(commandId, ct));
    }

    private Task<WhisparrResponse> GeneratedReadAsync<TApi, TResponse>(
        Func<TApi, Task<TResponse>> call, TimeSpan? budget = null)
        where TApi : class
        where TResponse : GeneratedClient.IApiResponse
        => WhisparrTransport.ReadAsync(() => GeneratedSendAsync(call, budget));

    // Every instance-side action goes through the one command route, sent once. The searches reach
    // it through this send too, so an attempt count added here would cover the requests that
    // download.
    private Task<WhisparrResponse> GeneratedCommandAsync(
        (string Name, JsonObject Payload) command, CancellationToken ct)
        => GeneratedSendAsync(
            (WhisparrApi.CommandApi api) => api.SendCommandAsync(command.Name, command.Payload, ct));

    private Task<WhisparrResponse> GeneratedSendAsync<TApi, TResponse>(
        Func<TApi, Task<TResponse>> call, TimeSpan? budget = null)
        where TApi : class
        where TResponse : GeneratedClient.IApiResponse
        => transport.GeneratedSendAsync(binding, budget ?? WhisparrTransport.RequestTimeout, call);

    private Task<WhisparrResponse> ActAsync(
        HttpMethod method, string path, JsonNode body, CancellationToken ct)
        => transport.SendAsync(
            binding,
            method,
            path,
            body,
            WhisparrTransport.RequestTimeout,
            ct);
}
