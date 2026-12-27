using Cove.Sdk;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Linking;

namespace WhisparrSync;

public sealed partial class WhisparrSync : FullExtensionBase
{
    // Identity and metadata come from extension.json, which Cove applies to this instance before it
    // reads any of them. An override declared here would win over the manifest, with no error.

    private ExtensionIdentity Identity => new(Id, Name);

    private AddedFilesLinkQueue? _addedFiles;

    public override async Task InitializeAsync(
        IServiceProvider services, CancellationToken ct = default)
    {
        _addedFiles = services.GetRequiredService<AddedFilesLinkQueue>();
        await base.InitializeAsync(services, ct).ConfigureAwait(false);
    }
}
