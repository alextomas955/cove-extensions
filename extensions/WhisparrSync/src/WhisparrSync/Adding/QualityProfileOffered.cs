using WhisparrSync.Connection;
using WhisparrSync.Contracts;

namespace WhisparrSync.Adding;

internal static class QualityProfileOffered
{
    /// <summary>None where Whisparr has the profile now.</summary>
    // Read before every change, because Whisparr refuses a profile it does not have with the same
    // status as any other bad body.
    internal static async Task<RefusalKind> RefusalOfAsync(
        int qualityProfileId, WhisparrTarget target, CancellationToken ct)
    {
        var profiles = target.Counted(await target.Instance.ReadQualityProfilesAsync(ct).ConfigureAwait(false));
        if (profiles.Value is { } listed)
        {
            return listed.Offered.Any(held => held.Id == qualityProfileId)
                ? RefusalKind.None
                : RefusalKind.ChosenQualityProfileGone;
        }

        return Refusal.OfRead(profiles) is var refusal and not RefusalKind.None
            ? refusal
            : RefusalKind.InstanceRefused;
    }
}
