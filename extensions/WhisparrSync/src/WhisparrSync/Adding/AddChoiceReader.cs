using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Adding;

/// <summary>Reads the quality profiles and the root folders the connected Whisparr offers an add.</summary>
/// <remarks>
/// Each list is read on its own, so a request that failed leaves the other list answered. An
/// instance the held setup reading calls unreachable is not asked.
/// </remarks>
internal sealed class AddChoiceReader(WhisparrAccess whisparr)
{
    public async Task<AddChoicesView> ReadAsync(CancellationToken ct)
    {
        var binding = await OutboundPair.BindingAsync(whisparr.Credentials, ct).ConfigureAwait(false);
        if (binding is null || whisparr.Setup.UnreachableAt(binding.BaseAddress.ToString()))
        {
            return new AddChoicesView(binding?.Instance, null, null, null, null);
        }

        var instance = whisparr.Instances(binding);
        var host = binding.BaseAddress.Host;
        var profiles = BodyOfAsync(
            instance.ReadQualityProfilesAsync,
            () => WhisparrSyncLog.QualityProfileReadFailed(whisparr.Log, host),
            ct);
        var rootFolders = BodyOfAsync(
            instance.ReadRootFoldersAsync,
            () => WhisparrSyncLog.ReportedRootReadFailed(whisparr.Log, host),
            ct);
        await Task.WhenAll(profiles, rootFolders).ConfigureAwait(false);

        var profileBody = await profiles.ConfigureAwait(false);
        var rootFolderBody = await rootFolders.ConfigureAwait(false);
        return new AddChoicesView(
            binding.Instance,
            AddChoiceProjector.QualityProfilesIn(profileBody),
            AddChoiceProjector.DefaultQualityProfileIn(profileBody)?.Id,
            AddChoiceProjector.RootFoldersIn(rootFolderBody),
            AddChoiceProjector.DefaultRootFolderIn(rootFolderBody));
    }

    // Null where no answer arrived or the instance turned the request down.
    private static async Task<string?> BodyOfAsync(
        Func<CancellationToken, Task<WhisparrResponse>> read, Action notAnswered, CancellationToken ct)
    {
        try
        {
            var answered = await read(ct).ConfigureAwait(false);
            return answered.Outcome() is MonitorRefusalKind.None ? answered.Body : null;
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            notAnswered();
            return null;
        }
    }
}
