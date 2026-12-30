using WhisparrSync.Adding;

namespace WhisparrSync.Syncing;

/// <summary>
/// How many scenes a sync set to monitored. <c>Refused</c> is a scene Whisparr declined to monitor or
/// gave no answer about, or one that it would download because it records no file for it. <c>LeftOut</c> is
/// a scene the user excluded, which is no failure.
/// </summary>
internal readonly record struct SceneMonitorTally(int Monitored, int Refused, int LeftOut = 0)
{
    // Also where nothing says the scene is monitored now: reported as monitored, it would leave the
    // user waiting for a download that never starts.
    internal static SceneMonitorTally NotMonitored => new(0, 1);

    internal static SceneMonitorTally For(SceneRegistration marked)
    {
        if (marked is SceneRegistration.Excluded)
        {
            return new SceneMonitorTally(0, 0, LeftOut: 1);
        }

        return marked is SceneRegistration.Registered ? new SceneMonitorTally(1, 0) : NotMonitored;
    }

    internal SceneMonitorTally Plus(SceneMonitorTally other)
        => new(Monitored + other.Monitored, Refused + other.Refused, LeftOut + other.LeftOut);
}
