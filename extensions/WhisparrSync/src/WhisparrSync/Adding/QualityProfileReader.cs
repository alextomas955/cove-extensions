using WhisparrSync.Contracts;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Adding;

/// <summary>Reads the quality profiles the connected Whisparr offers an add.</summary>
/// <remarks>An instance the held setup reading calls unreachable is not asked.</remarks>
internal sealed class QualityProfileReader(WhisparrTargets targets, SetupReadingHold setup)
{
    public async Task<QualityProfilesView> ReadAsync(CancellationToken ct)
    {
        var instance = await targets.ClientAsync(ct).ConfigureAwait(false);
        var profiles = instance is null || setup.UnreachableAt(instance.Binding.BaseAddress.ToString())
            ? null
            : (await instance.ReadQualityProfilesAsync(ct).ConfigureAwait(false)).Value;

        return new QualityProfilesView(
            instance?.Binding.Instance,
            profiles is null
                ? null
                : [.. profiles.Offered.Select(held => new QualityProfileChoice(held.Id, held.Name))],
            profiles?.First?.Id);
    }
}
