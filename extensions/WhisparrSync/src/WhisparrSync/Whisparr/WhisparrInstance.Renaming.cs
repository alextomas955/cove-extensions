using WhisparrSync.Contracts;

namespace WhisparrSync.Whisparr;

// Turning the instance's own file naming on or off.
internal sealed partial class WhisparrInstance
{
    internal const string NamingPath = "api/v5/config/naming";

    // The replacement is the answer itself with the named members changed, for the reason
    // MoveEntityFolderAsync composes its own: this route replaces the whole row, so a member the
    // generated resource does not declare, or a format left out, would be reset.
    public async Task<WhisparrResponse> SetRenamingAsync(
        RenamingFlags members, bool enabled, CancellationToken ct)
    {
        var held = await ReadNamingSettingsAsync(ct).ConfigureAwait(false);
        if (held.Outcome() is not MonitorRefusalKind.None)
        {
            return held;
        }

        if (RenamingFlags.In(held.Body) is null
            || WhisparrPayloadReader.ObjectIn(held.Body) is not { } naming)
        {
            // A success carrying no naming to edit. Handed back unchanged it would report a change
            // that was never sent.
            return held with { Refusal = MonitorRefusalKind.InstanceRefused };
        }

        members.Set(naming, enabled);
        return await ActAsync(HttpMethod.Put, NamingPath, naming, ct).ConfigureAwait(false);
    }
}
