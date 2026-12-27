using System.Diagnostics;
using Cove.Core.Interfaces;

namespace WhisparrSync.Adding;

internal enum SceneRegistration
{
    Registered,

    AlreadyHeld,

    // A scene the instance already held, moved to the folder the library run built for it. An
    // "Add my scenes" run never answers this.
    Moved,

    // On the instance's exclusion list, so it was sent no request that would take it off.
    Excluded,

    // The instance holds no row for it and the run was not to add one, so nothing was sent.
    NotHeld,

    // The instance holds no row for it, and the run could compose no add for it, so nothing was sent.
    NotAdded,

    Refused,

    // No readable answer says whether the instance took it. Also a scene that was sent no add, because
    // the read that says whether it is excluded had no readable answer.
    Unanswered,
}

// How the offers of one run ended.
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

    // A scene Whisparr already had is skipped, because nothing changed. A moved one succeeded, because the
    // run did change something.
    internal static JobUnitOutcome UnitOutcomeOf(SceneRegistration registration)
        => registration switch
        {
            SceneRegistration.Registered or SceneRegistration.Moved => JobUnitOutcome.Succeeded,
            SceneRegistration.AlreadyHeld
                or SceneRegistration.Excluded
                or SceneRegistration.NotHeld => JobUnitOutcome.Skipped,
            SceneRegistration.NotAdded
                or SceneRegistration.Refused
                or SceneRegistration.Unanswered => JobUnitOutcome.Failed,
            _ => throw new UnreachableException(),
        };
}
