using System.Diagnostics;
using Cove.Core.Interfaces;

namespace WhisparrSync.Adding;

internal enum SceneRegistration
{
    Registered,

    AlreadyHeld,

    // A scene Whisparr already held, moved to the folder the library sync built for it.
    Moved,

    // Its exclusion was removed. Whisparr monitors it, so it can download it from now on.
    StillMonitored,

    // On Whisparr's exclusion list, so no request was sent that would take it off.
    Excluded,

    // A video of the library has the same file, so the run left it out.
    MayBeOwned,

    // Whisparr holds no row for it and the run was not to add one.
    NotHeld,

    // Whisparr holds no row for it, and the run could compose no add for it.
    NotAdded,

    Refused,

    // No readable answer says whether Whisparr took it, or whether it is excluded.
    Unanswered,
}

internal sealed class RegistrationTally
{
    private readonly int[] _counts = new int[Enum.GetValues<SceneRegistration>().Length];

    internal int this[SceneRegistration registration] => _counts[(int)registration];

    internal int Offered => _counts.Sum();

    internal int Failed
        => this[SceneRegistration.NotAdded]
            + this[SceneRegistration.Refused]
            + this[SceneRegistration.Unanswered];

    internal bool EveryOneFailed => Offered > 0 && Failed == Offered;

    internal void Record(SceneRegistration registration) => _counts[(int)registration]++;

    internal RegistrationTally Plus(RegistrationTally other)
    {
        var sum = new RegistrationTally();
        for (var registration = 0; registration < _counts.Length; registration++)
        {
            sum._counts[registration] = _counts[registration] + other._counts[registration];
        }

        return sum;
    }

    // A scene Whisparr already had is skipped, because nothing changed. One that is still monitored is
    // skipped too: the tab shows no result of a run whose every unit succeeded.
    internal static JobUnitOutcome UnitOutcomeOf(SceneRegistration registration)
        => registration switch
        {
            SceneRegistration.Registered or SceneRegistration.Moved => JobUnitOutcome.Succeeded,
            SceneRegistration.AlreadyHeld
                or SceneRegistration.StillMonitored
                or SceneRegistration.Excluded
                or SceneRegistration.MayBeOwned
                or SceneRegistration.NotHeld => JobUnitOutcome.Skipped,
            SceneRegistration.NotAdded
                or SceneRegistration.Refused
                or SceneRegistration.Unanswered => JobUnitOutcome.Failed,
            _ => throw new UnreachableException(),
        };
}
