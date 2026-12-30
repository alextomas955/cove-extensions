using Cove.Core.Auth;
using Cove.Sdk;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Api;
using WhisparrSync.ChangedIds;
using WhisparrSync.Deleting;
using WhisparrSync.Linking;

namespace WhisparrSync;

public sealed partial class WhisparrSync : FullExtensionBase, IPermissionContributor
{
    // Identity and metadata come from extension.json, which Cove applies to this instance before it
    // reads any of them. An override declared here would win over the manifest, with no error.

    private ExtensionIdentity Identity => new(Id, Name);

    private AddedFilesLinkQueue? _addedFiles;

    private DeletedFilesQueue? _deletedFiles;

    private ChangedIdsQueue? _changedIds;

    // Cove reads this once, when it starts.
    public IEnumerable<PermissionDefinition> ContributePermissions() => [RoutePermissions.UseDefinition];

    public override async Task InitializeAsync(
        IServiceProvider services, CancellationToken ct = default)
    {
        _addedFiles = services.GetRequiredService<AddedFilesLinkQueue>();
        _deletedFiles = services.GetRequiredService<DeletedFilesQueue>();
        _changedIds = services.GetRequiredService<ChangedIdsQueue>();
        await _deletedFiles.StartingAsync(ct).ConfigureAwait(false);
        await base.InitializeAsync(services, ct).ConfigureAwait(false);
    }
}
