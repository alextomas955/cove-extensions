using WhisparrSync.Options;

namespace WhisparrSync.Tests;

// The folder answers live in a nullable slot. A test that cares about them would otherwise carry the
// slot plumbing in every arrangement and every assertion.
internal static class InstanceSettingsShorthand
{
    internal static WhisparrSyncInstanceSettings Instance(this WhisparrSyncOptions options)
        => options.InstanceSettingsOrEmpty;

    internal static WhisparrSyncOptions WithInstance(
        this WhisparrSyncOptions options,
        List<OutboundRootMapping>? outboundMappings = null,
        List<OutboundRootRefusal>? outboundRefusals = null,
        List<ImportRootRefusals>? importRefusals = null)
    {
        var held = options.InstanceSettingsOrEmpty;

        return options with
        {
            InstanceSettings = held with
            {
                OutboundMappings = outboundMappings ?? held.OutboundMappings,
                OutboundRefusals = outboundRefusals ?? held.OutboundRefusals,
                ImportRefusals = importRefusals ?? held.ImportRefusals,
            },
        };
    }
}
