using System.Text.Json.Nodes;
using WhisparrSync.Contracts;

namespace WhisparrSync.Whisparr;

// Turning settings of the instance on or off.
internal sealed partial class WhisparrInstance
{
    internal const string NamingPath = "api/v5/config/naming";

    internal const string MediaManagementPath = "api/v5/config/mediamanagement";

    public async Task<WhisparrResponse> SetRenamingAsync(
        RenamingFlags members, bool enabled, CancellationToken ct)
        => await ReplaceSettingsAsync(
            NamingPath,
            await ReadNamingSettingsAsync(ct).ConfigureAwait(false),
            naming => RenamingFlags.In(naming) is not null,
            naming => members.Set(naming, enabled),
            ct).ConfigureAwait(false);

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
