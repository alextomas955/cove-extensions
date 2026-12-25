using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using GeneratedClient = Whisparr5.Net.Client;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

// One instance, bound to the address and key it answers on. Presence here is a scene add, and a
// studio or performer the scene names arrives as a side effect of one.
//
// No member takes an address or key: both arrive on the binding, so a read and the write after it
// cannot name different instances. Requests go through the generated Whisparr client, except the
// verbs hand-composed onto the routes below and sent through the transport, so the same bounds
// apply.
internal sealed partial class WhisparrInstance(
    WhisparrBinding binding,
    WhisparrTransport transport,
    ILogger log)
    : IWhisparrClient
{
    // Relative, so they compose onto a base address carrying a URL base (a reverse-proxy subpath).
    internal const string ExclusionsPath = "api/v5/exclusions";
    internal const string ScenePath = "api/v5/movie";
    internal const string NotificationPath = "api/v5/notification";

    // The identifier comes from a stored identity row rather than from a caller. The generated client
    // escapes it as one path segment, so a value carrying a separator names no other route.
    private static string Named(string foreignId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(foreignId);
        return foreignId;
    }

    public Task<WhisparrResponse> ReadRootFoldersAsync(CancellationToken ct)
        => GeneratedReadAsync(api => api.Api<WhisparrApi.IRootFolderApi>().GetRootfolderAsync(ct));

    public Task<WhisparrResponse> ReadMetadataSourceAsync(CancellationToken ct)
        => GeneratedReadAsync(
            api => api.Api<WhisparrApi.IMetadataSourceApi>().GetConfigMetadatasourceAsync(ct));

    public Task<WhisparrResponse> ReadHostSettingsAsync(CancellationToken ct)
        => GeneratedReadAsync(api => api.Api<WhisparrApi.IHostConfigApi>().GetConfigHostAsync(ct));

    public Task<WhisparrResponse> ReadQualityProfilesAsync(CancellationToken ct)
        => GeneratedReadAsync(api => api.Api<WhisparrApi.IQualityProfileApi>().GetQualityprofileAsync(ct));

    public Task<WhisparrResponse> ReadHealthAsync(CancellationToken ct)
        => GeneratedReadAsync(api => api.Api<WhisparrApi.IHealthApi>().GetHealthAsync(ct));

    public Task<WhisparrResponse> ReadQueueStatusAsync(CancellationToken ct)
        => GeneratedReadAsync(api => api.Api<WhisparrApi.IQueueStatusApi>().GetQueueStatusAsync(ct));

    public Task<WhisparrResponse> ReadHistoryAsync(int page, int pageSize, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        return GeneratedReadAsync(
            api => api.Api<WhisparrApi.IHistoryApi>().GetHistoryAsync(
                page: page,
                pageSize: pageSize,
                sortKey: WhisparrTransport.NewestFirstSortKey,
                sortDirection: Whisparr5.Net.Model.SortDirection.Descending,
                includeMovie: true,
                cancellationToken: ct));
    }

    public Task<WhisparrResponse> ReadCommandAsync(int commandId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(commandId, 1);

        return GeneratedReadAsync(
            api => api.Api<WhisparrApi.ICommandApi>().GetCommandByIdAsync(commandId, ct));
    }


    private Task<WhisparrResponse> GeneratedReadAsync<TResponse>(
        Func<GeneratedClientRegistry.Lease, Task<TResponse>> call, TimeSpan? budget = null)
        where TResponse : GeneratedClient.IApiResponse
        => transport.GeneratedReadAsync(Target(budget), call);

    // Every instance-side action goes through the one command route, sent once. The searches reach
    // it through this send too, so an attempt count added here would cover the requests that
    // download.
    private Task<WhisparrResponse> GeneratedCommandAsync(
        (string Name, JsonObject Payload) command, CancellationToken ct)
        => GeneratedSendAsync(
            api => api.Api<WhisparrApi.CommandApi>().SendCommandAsync(command.Name, command.Payload, ct));

    private Task<WhisparrResponse> GeneratedSendAsync<TResponse>(
        Func<GeneratedClientRegistry.Lease, Task<TResponse>> call, TimeSpan? budget = null)
        where TResponse : GeneratedClient.IApiResponse
        => transport.GeneratedSendAsync(Target(budget), call);

    private WhisparrTarget Target(TimeSpan? budget)
        => new(binding.BaseAddress, binding.ApiKey, budget ?? WhisparrTransport.RequestTimeout);

    private Task<WhisparrResponse> ActAsync(
        HttpMethod method, string path, JsonNode body, CancellationToken ct)
        => transport.SendAsync(
            binding.BaseAddress,
            binding.ApiKey,
            method,
            path,
            body,
            WhisparrTransport.RequestTimeout,
            ct);
}
