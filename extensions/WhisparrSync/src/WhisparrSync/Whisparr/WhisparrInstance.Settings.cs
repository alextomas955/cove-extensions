using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrApi = Whisparr5.Net.Api;
using WhisparrModel = Whisparr5.Net.Model;

namespace WhisparrSync.Whisparr;

internal sealed partial class WhisparrInstance
{
    // Whisparr makes the tag when it first needs it. It also puts it on newer scenes, and on studios
    // and performers that it creates, so the tag does not say that a scene is older.
    private const string StartDateTag = "start-date";

    internal const string NamingPath = "api/v5/config/naming";

    internal const string MediaManagementPath = "api/v5/config/mediamanagement";

    internal const string HostPath = "api/v5/config/host";

    internal const string IndexerPath = "api/v5/config/indexer";

    /// <summary>
    /// The source Whisparr reads its scenes from. Until the answer says it is locked, the user can
    /// still change it. A source this extension does not read is an answer that could not be read.
    /// </summary>
    /// <param name="lost">Asked for the level only where the read brought no answer.</param>
    public async Task<WhisparrAnswer<StatedMetadataSource>> ReadMetadataSourceAsync(
        Func<LogLevel> lost, CancellationToken ct)
        => (await GeneratedReadAsync(
                (WhisparrApi.MetadataSourceApi api) => api.GetConfigMetadatasourceAsync(ct),
                ct,
                lost: lost,
                about: "its metadata source")
                .ConfigureAwait(false))
            .Read(WhisparrSettingsProjector.SourceIn);

    public async Task<WhisparrAnswer<bool?>> ReadMonitorsNewItemsAsync(CancellationToken ct)
        => (await HostAsync(ct).ConfigureAwait(false)).Read(WhisparrSettingsProjector.MonitorsNewItems);

    private Task<WhisparrAnswer<string>> HostAsync(CancellationToken ct)
        => GeneratedReadAsync(
            (WhisparrApi.HostConfigApi api) => api.GetConfigHostAsync(ct), ct, about: Settings);

    /// <summary>
    /// Fills in the tag names that Whisparr needs for a start date, where there are none. Whisparr then
    /// adds a scene older than the date of its studio or performer unmonitored. With no name it puts the
    /// scene on its exclusion list.
    /// </summary>
    // The resource also holds the login. Whisparr takes a masked password as unchanged, and writes
    // no value that equals the one in force, so one from an environment variable is not stored. It
    // refuses the write where a saved login is incomplete.
    public async Task<WhisparrAnswer> NameStartDateTagsAsync(CancellationToken ct)
    {
        var held = await HostAsync(ct).ConfigureAwait(false);
        if (WhisparrPayloadReader.ObjectIn(held.Value) is { } settings && UnnamedTagsIn(settings) is [])
        {
            return held;
        }

        return await ReplaceAsync(
            HostPath,
            held,
            host => WhisparrSettingsProjector.StartDateTagSettings.All(host.ContainsKey),
            host =>
            {
                foreach (var member in UnnamedTagsIn(host))
                {
                    host[member] = StartDateTag;
                }
            },
            ct).ConfigureAwait(false);

        static List<string> UnnamedTagsIn(JsonObject host)
            => [.. WhisparrSettingsProjector.StartDateTagSettings
                .Where(member => WhisparrPayloadReader.NonBlankText(host, member) is null)];
    }

    /// <summary>
    /// With the hard-link setting off, the import of a download copies the file in full while its torrent
    /// seeds. With the folder rename on, Whisparr moves the files itself.
    /// </summary>
    public async Task<WhisparrAnswer<MediaManagementSettings>> ReadMediaManagementAsync(CancellationToken ct)
        => (await MediaManagementAsync(ct).ConfigureAwait(false))
            .Read(WhisparrSettingsProjector.MediaManagement);

    private Task<WhisparrAnswer<string>> MediaManagementAsync(CancellationToken ct)
        => GeneratedReadAsync(
            (WhisparrApi.MediaManagementConfigApi api) => api.GetConfigMediamanagementAsync(ct), ct, about: Settings);

    public async Task<WhisparrAnswer<RenamingFlags?>> ReadNamingSettingsAsync(CancellationToken ct)
        => (await NamingAsync(ct).ConfigureAwait(false)).Read(RenamingFlags.In);

    private Task<WhisparrAnswer<string>> NamingAsync(CancellationToken ct)
        => GeneratedReadAsync(
            (WhisparrApi.NamingConfigApi api) => api.GetConfigNamingAsync(ct), ct, about: Settings);

    /// <summary>
    /// Changes only the names of later downloads. Whisparr checks the whole resource on a write, so
    /// it can refuse one for a naming format it saved earlier and no longer accepts.
    /// </summary>
    public async Task<WhisparrAnswer> SetRenamingAsync(
        RenamingFlags members, bool enabled, CancellationToken ct)
        => await ReplaceAsync(
            NamingPath,
            await NamingAsync(ct).ConfigureAwait(false),
            naming => RenamingFlags.In(naming) is not null,
            naming => members.Set(naming, enabled),
            ct).ConfigureAwait(false);

    /// <summary>
    /// Whisparr checks the whole resource on a write, so it can refuse one for another setting,
    /// such as a recycle bin folder that is gone.
    /// </summary>
    public async Task<WhisparrAnswer> SetSetupSettingAsync(
        SetupSetting setting, bool enabled, CancellationToken ct)
    {
        if (setting is SetupSetting.SceneFolders)
        {
            return await ReplaceAsync(
                NamingPath,
                await NamingAsync(ct).ConfigureAwait(false),
                naming => SceneFolderFormat.IsShared(naming) is not null,
                SceneFolderFormat.Share,
                ct).ConfigureAwait(false);
        }

        var member = WhisparrSettingsProjector.MemberOf(setting);
        return await ReplaceAsync(
            setting is SetupSetting.TitleSearch ? IndexerPath : MediaManagementPath,
            await SettingsWithAsync(setting, ct).ConfigureAwait(false),
            settings => WhisparrPayloadReader.Flag(settings, member) is not null,
            settings => settings[member] = enabled,
            ct).ConfigureAwait(false);
    }

    /// <summary>In minutes. Zero means that Whisparr reads no feed of an indexer.</summary>
    public async Task<WhisparrAnswer<int?>> ReadRssSyncIntervalAsync(CancellationToken ct)
        => (await IndexerSettingsAsync(ct).ConfigureAwait(false)).Read(WhisparrSettingsProjector.RssSyncInterval);

    /// <summary>
    /// Whisparr takes the new interval without a restart. It takes zero, and else only what its own
    /// settings page offers.
    /// </summary>
    public async Task<WhisparrAnswer> SetRssSyncIntervalAsync(int minutes, CancellationToken ct)
        => await ReplaceAsync(
            IndexerPath,
            await IndexerSettingsAsync(ct).ConfigureAwait(false),
            settings => settings.ContainsKey(WhisparrSettingsProjector.RssSyncIntervalSetting),
            settings => settings[WhisparrSettingsProjector.RssSyncIntervalSetting] = minutes,
            ct).ConfigureAwait(false);

    public async Task<WhisparrAnswer<IReadOnlyList<WhisparrIndexer>>> ReadIndexersAsync(CancellationToken ct)
        => (await GeneratedReadAsync(
                (WhisparrApi.IndexerApi api) => api.GetIndexerAsync(ct), ct, about: Indexers)
                .ConfigureAwait(false))
            .Read(IndexerProjector.ListIn);

    /// <summary>
    /// Whether Whisparr searches these indexers by itself. The user's own search in Whisparr is another
    /// flag, which stays. Every id must be one that Whisparr has, because it fails the whole write on
    /// the first it does not.
    /// </summary>
    public async Task<WhisparrAnswer> SetAutomaticSearchAsync(
        IReadOnlyList<int> indexerIds, bool enabled, CancellationToken ct)
        => await GeneratedSendAsync(
            (WhisparrApi.IndexerApi api) => api.PutIndexerBulkAsync(
                new WhisparrModel.IndexerBulkResource
                {
                    Ids = [.. indexerIds],
                    EnableAutomaticSearch = enabled,
                },
                ct),
            ct,
            about: Indexers).ConfigureAwait(false);

    public async Task<WhisparrAnswer<bool?>> ReadSearchesTitlesAsync(CancellationToken ct)
        => (await IndexerSettingsAsync(ct).ConfigureAwait(false)).Read(WhisparrSettingsProjector.SearchesTitles);

    private Task<WhisparrAnswer<string>> IndexerSettingsAsync(CancellationToken ct)
        => GeneratedReadAsync(
            (WhisparrApi.IndexerConfigApi api) => api.GetConfigIndexerAsync(ct), ct, about: Settings);

    public async Task<WhisparrAnswer<bool?>> ReadSharesSceneFoldersAsync(CancellationToken ct)
        => (await NamingAsync(ct).ConfigureAwait(false)).Read(
            body => WhisparrPayloadReader.ObjectIn(body) is { } naming ? SceneFolderFormat.IsShared(naming) : null);

    public async Task<WhisparrAnswer<bool?>> ReadSetupSettingAsync(SetupSetting setting, CancellationToken ct)
        => setting is SetupSetting.SceneFolders
            ? await ReadSharesSceneFoldersAsync(ct).ConfigureAwait(false)
            : (await SettingsWithAsync(setting, ct).ConfigureAwait(false)).Read(
            body => WhisparrPayloadReader.ObjectIn(body) is { } settings
                ? WhisparrPayloadReader.Flag(settings, WhisparrSettingsProjector.MemberOf(setting))
                : null);

    private Task<WhisparrAnswer<string>> SettingsWithAsync(SetupSetting setting, CancellationToken ct)
        => setting is SetupSetting.TitleSearch ? IndexerSettingsAsync(ct) : MediaManagementAsync(ct);

    // The answer itself with the named members changed. These routes replace what they are sent, so
    // a member left out would be reset.
    private async Task<WhisparrAnswer> ReplaceAsync(
        string path,
        WhisparrAnswer<string> held,
        Predicate<JsonObject> isReadable,
        Action<JsonObject> edit,
        CancellationToken ct,
        string about = Settings)
    {
        if (held.Outcome is not (WhisparrOutcome.Accepted or WhisparrOutcome.TooLarge))
        {
            return held;
        }

        if (WhisparrPayloadReader.ObjectIn(held.Value) is not { } resource || !isReadable(resource))
        {
            // Handed back as it is, this answer would report a change that was never sent.
            return new WhisparrAnswer(WhisparrOutcome.Refused, held.StatusCode);
        }

        edit(resource);
        return await ActAsync(HttpMethod.Put, path, resource, about, ct).ConfigureAwait(false);
    }
}
