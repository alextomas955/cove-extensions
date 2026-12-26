using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Adding;

/// <summary>Reads the quality profiles the connected Whisparr offers an add.</summary>
/// <remarks>An instance the held setup reading calls unreachable is not asked.</remarks>
internal sealed class QualityProfileReader(WhisparrAccess whisparr)
{
    public async Task<QualityProfilesView> ReadAsync(CancellationToken ct)
    {
        var binding = await OutboundPair.BindingAsync(whisparr.Credentials, ct).ConfigureAwait(false);
        var body = binding is null || whisparr.Setup.UnreachableAt(binding.BaseAddress.ToString())
            ? null
            : await BodyFromAsync(binding, ct).ConfigureAwait(false);

        return new QualityProfilesView(
            binding?.Instance,
            QualityProfileProjector.ProfilesIn(body),
            QualityProfileProjector.DefaultIn(body)?.Id);
    }

    // Null where no answer arrived or the instance turned the request down.
    private async Task<string?> BodyFromAsync(WhisparrBinding binding, CancellationToken ct)
    {
        var answered = await Containment.AnswerOrNullAsync(
            () => whisparr.Instances(binding).ReadQualityProfilesAsync(ct),
            "its quality profiles",
            binding,
            whisparr.Log,
            ct).ConfigureAwait(false);

        return answered?.Outcome() is MonitorRefusalKind.None ? answered.Body : null;
    }
}
