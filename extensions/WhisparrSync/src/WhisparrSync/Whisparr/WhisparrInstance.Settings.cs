using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

// The settings of the instance: read whole, and turned on or off.
internal sealed partial class WhisparrInstance
{
    internal const string NamingPath = "api/v5/config/naming";

    internal const string MediaManagementPath = "api/v5/config/mediamanagement";

    /// <summary>Reads the instance's whole media management resource.</summary>
    /// <remarks>
    /// The setup check takes two settings from it. Attaching an owned file transfers no file data
    /// while the hard-link setting is on, and with it off every import mode duplicates the data. With
    /// the automatic folder rename on, the instance moves the attached files itself. Nothing is
    /// attached while either is wrong.
    /// </remarks>
    public Task<WhisparrResponse> ReadMediaManagementAsync(CancellationToken ct)
        => GeneratedReadAsync(
            (WhisparrApi.MediaManagementConfigApi api) => api.GetConfigMediamanagementAsync(ct));

    /// <summary>Reads the instance's whole naming resource.</summary>
    /// <remarks>
    /// These config routes replace what they are sent, so a write that does not carry the whole
    /// answer back resets every member it leaves out.
    /// </remarks>
    public Task<WhisparrResponse> ReadNamingSettingsAsync(CancellationToken ct)
        => GeneratedReadAsync(
            (WhisparrApi.NamingConfigApi api) => api.GetConfigNamingAsync(ct));

    /// <summary>
    /// Turns the rename settings <paramref name="members"/> names on or off, and changes nothing else
    /// in the naming resource.
    /// </summary>
    /// <remarks>
    /// The two settings decide the name of a file the instance downloads later. No file that exists
    /// is renamed or moved. The instance checks the whole resource on a write, so it can refuse one
    /// for a naming format it saved earlier and no longer accepts.
    /// </remarks>
    public async Task<WhisparrResponse> SetRenamingAsync(
        RenamingFlags members, bool enabled, CancellationToken ct)
        => await ReplaceSettingsAsync(
            NamingPath,
            await ReadNamingSettingsAsync(ct).ConfigureAwait(false),
            naming => RenamingFlags.In(naming) is not null,
            naming => members.Set(naming, enabled),
            ct).ConfigureAwait(false);

    /// <summary>
    /// Turns the media management setting <paramref name="member"/> on or off, and changes nothing
    /// else in the media management resource.
    /// </summary>
    /// <remarks>
    /// The instance checks the whole resource on a write, so it can refuse one for another setting,
    /// such as a recycle bin folder that is gone.
    /// </remarks>
    public async Task<WhisparrResponse> SetMediaManagementAsync(
        string member, bool enabled, CancellationToken ct)
        => await ReplaceSettingsAsync(
            MediaManagementPath,
            await ReadMediaManagementAsync(ct).ConfigureAwait(false),
            settings => WhisparrPayloadReader.Flag(settings, member) is not null,
            settings => settings[member] = enabled,
            ct).ConfigureAwait(false);

    // The replacement is the answer itself with the named members changed, for the reason
    // MoveEntityFolderAsync composes its own: these routes replace what they are sent, so a member
    // the generated resource does not declare, or a format left out, would be reset.
    private async Task<WhisparrResponse> ReplaceSettingsAsync(
        string path,
        WhisparrResponse held,
        Predicate<JsonObject> isReadable,
        Action<JsonObject> edit,
        CancellationToken ct)
    {
        if (held.Outcome() is not MonitorRefusalKind.None)
        {
            return held;
        }

        if (WhisparrPayloadReader.ObjectIn(held.Body) is not { } settings || !isReadable(settings))
        {
            // A success carrying nothing to edit. Handed back unchanged it would report a change
            // that was never sent.
            return held with { Refusal = MonitorRefusalKind.InstanceRefused };
        }

        edit(settings);
        return await ActAsync(HttpMethod.Put, path, settings, ct).ConfigureAwait(false);
    }
}
