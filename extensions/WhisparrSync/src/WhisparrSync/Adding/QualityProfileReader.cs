using WhisparrSync.Connection;
using WhisparrSync.Contracts;

namespace WhisparrSync.Adding;

/// <summary>Reads the quality profiles the connected Whisparr offers an add.</summary>
/// <remarks>An instance the held setup reading calls unreachable is not asked.</remarks>
internal sealed class QualityProfileReader(WhisparrAccess whisparr)
{
    public async Task<QualityProfilesView> ReadAsync(CancellationToken ct)
    {
        var binding = await OutboundPair.BindingAsync(whisparr.Credentials, ct).ConfigureAwait(false);
        var profiles = binding is null || whisparr.Setup.UnreachableAt(binding.BaseAddress.ToString())
            ? null
            : (await whisparr.Instances(binding).ReadQualityProfilesAsync(ct).ConfigureAwait(false)).Value;

        return new QualityProfilesView(
            binding?.Instance,
            profiles is null
                ? null
                : [.. profiles.Offered.Select(held => new QualityProfileChoice(held.Id, held.Name))],
            profiles?.First?.Id);
    }
}
