using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

// The settings of the instance: read whole, and turned on or off.
internal sealed partial class WhisparrInstance
{
    internal const string NamingPath = "api/v5/config/naming";

    internal const string MediaManagementPath = "api/v5/config/mediamanagement";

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

    /// <summary>Reads whether the instance monitors the new scenes it finds.</summary>
    public async Task<WhisparrAnswer<bool?>> ReadMonitorsNewItemsAsync(CancellationToken ct)
        => (await GeneratedReadAsync(
                (WhisparrApi.HostConfigApi api) => api.GetConfigHostAsync(ct), ct, about: Settings)
                .ConfigureAwait(false))
            .Read(WhisparrSettingsProjector.MonitorsNewItems);

    /// <summary>Reads whether the instance hard-links the files it imports and renames folders.</summary>
    /// <remarks>
    /// Attaching an owned file transfers no file data
    /// while the hard-link setting is on, and with it off every import mode duplicates the data. With
    /// the automatic folder rename on, the instance moves the attached files itself. Nothing is
    /// attached while either is wrong.
    /// </remarks>
    public async Task<WhisparrAnswer<MediaManagementSettings>> ReadMediaManagementAsync(CancellationToken ct)
        => (await MediaManagementAsync(ct).ConfigureAwait(false))
            .Read(WhisparrSettingsProjector.MediaManagement);

    private Task<WhisparrAnswer<string>> MediaManagementAsync(CancellationToken ct)
        => GeneratedReadAsync(
            (WhisparrApi.MediaManagementConfigApi api) => api.GetConfigMediamanagementAsync(ct), ct, about: Settings);

    /// <summary>Reads the two rename settings of the instance's naming resource.</summary>
    public async Task<WhisparrAnswer<RenamingFlags?>> ReadNamingSettingsAsync(CancellationToken ct)
        => (await NamingAsync(ct).ConfigureAwait(false)).Read(RenamingFlags.In);

    private Task<WhisparrAnswer<string>> NamingAsync(CancellationToken ct)
        => GeneratedReadAsync(
            (WhisparrApi.NamingConfigApi api) => api.GetConfigNamingAsync(ct), ct, about: Settings);

    /// <summary>
    /// Turns the rename settings <paramref name="members"/> names on or off, and changes nothing else
    /// in the naming resource.
    /// </summary>
    /// <remarks>
    /// The two settings decide the name of a file the instance downloads later. No file that exists
    /// is renamed or moved. The instance checks the whole resource on a write, so it can refuse one
    /// for a naming format it saved earlier and no longer accepts.
    /// </remarks>
    public async Task<WhisparrAnswer> SetRenamingAsync(
        RenamingFlags members, bool enabled, CancellationToken ct)
        => await ReplaceSettingsAsync(
            NamingPath,
            await NamingAsync(ct).ConfigureAwait(false),
            naming => RenamingFlags.In(naming) is not null,
            naming => members.Set(naming, enabled),
            ct).ConfigureAwait(false);

    /// <summary>
    /// Turns the media management setting <paramref name="setting"/> names on or off, and changes nothing
    /// else in the media management resource.
    /// </summary>
    /// <remarks>
    /// The instance checks the whole resource on a write, so it can refuse one for another setting,
    /// such as a recycle bin folder that is gone.
    /// </remarks>
    public async Task<WhisparrAnswer> SetMediaManagementAsync(
        SetupSetting setting, bool enabled, CancellationToken ct)
    {
        var member = WhisparrSettingsProjector.MemberOf(setting);
        return await ReplaceSettingsAsync(
            MediaManagementPath,
            await MediaManagementAsync(ct).ConfigureAwait(false),
            settings => WhisparrPayloadReader.Flag(settings, member) is not null,
            settings => settings[member] = enabled,
            ct).ConfigureAwait(false);
    }

    // The replacement is the answer itself with the named members changed. These routes replace what
    // they are sent, so a member the generated resource does not declare, or a format left out, would
    // be reset.
    private async Task<WhisparrAnswer> ReplaceSettingsAsync(
        string path,
        WhisparrAnswer<string> held,
        Predicate<JsonObject> isReadable,
        Action<JsonObject> edit,
        CancellationToken ct)
    {
        if (held.Outcome is not (WhisparrOutcome.Accepted or WhisparrOutcome.TooLarge))
        {
            return held;
        }

        if (WhisparrPayloadReader.ObjectIn(held.Value) is not { } settings || !isReadable(settings))
        {
            // Handed back as it is, this answer would report a change that was never sent.
            return new WhisparrAnswer(WhisparrOutcome.Refused, held.StatusCode);
        }

        edit(settings);
        return await ActAsync(HttpMethod.Put, path, settings, Settings, ct).ConfigureAwait(false);
    }
}
