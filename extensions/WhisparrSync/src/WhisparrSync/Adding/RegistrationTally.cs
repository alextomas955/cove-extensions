using System.Diagnostics;
using Cove.Core.Interfaces;

namespace WhisparrSync.Adding;

internal enum SceneRegistration
{
    Registered,

    AlreadyHeld,

    // A scene the instance already held, moved to the folder the library run built for it. The
    // add-all-missing run never answers this.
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

// How the offers of one run ended. A value this does not name throws rather than counting as
// refused, so a new registration outcome cannot be dropped into another figure.
internal sealed class RegistrationTally
{
    internal int Registered { get; private set; }

    internal int AlreadyHeld { get; private set; }

    internal int Moved { get; private set; }

    internal int Excluded { get; private set; }

    internal int NotHeld { get; private set; }

    internal int NotAdded { get; private set; }

    internal int Refused { get; private set; }

    internal int Unanswered { get; private set; }

    internal void Record(SceneRegistration registration)
    {
        switch (registration)
        {
            case SceneRegistration.Registered:
                Registered++;
                break;
            case SceneRegistration.AlreadyHeld:
                AlreadyHeld++;
                break;
            case SceneRegistration.Moved:
                Moved++;
                break;
            case SceneRegistration.Excluded:
                Excluded++;
                break;
            case SceneRegistration.NotHeld:
                NotHeld++;
                break;
            case SceneRegistration.NotAdded:
                NotAdded++;
                break;
            case SceneRegistration.Refused:
                Refused++;
                break;
            case SceneRegistration.Unanswered:
                Unanswered++;
                break;
            default:
                throw new ArgumentOutOfRangeException(
                    nameof(registration), registration, "This is not a registration outcome.");
        }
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
