using Cove.Sdk;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Linking;

namespace WhisparrSync;

public sealed partial class WhisparrSync : FullExtensionBase
{
    // Identity and metadata come from extension.json, which the host applies to this instance
    // (IManifestAware.ApplyManifest) before it reads any of them. The host reads each value straight
    // off the property, so an override declared here overrides the manifest silently.

    private ExtensionIdentity Identity => new(Id, Name);

    private AddedFilesLinkQueue? _addedFiles;

    public override async Task InitializeAsync(
        IServiceProvider services, CancellationToken ct = default)
    {
        _addedFiles = services.GetRequiredService<AddedFilesLinkQueue>();
        await base.InitializeAsync(services, ct).ConfigureAwait(false);
    }
}
