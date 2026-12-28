using WhisparrSync.Whisparr;

namespace WhisparrSync.Syncing;

/// <summary>
/// How many scenes a sync set to monitored. <c>Refused</c> is a scene Whisparr declined to monitor
/// or gave no answer about. <c>LeftOut</c> is a scene the user excluded, which is no failure.
/// </summary>
internal readonly record struct SceneMonitorTally(int Monitored, int Refused, int LeftOut = 0)
{
    internal static SceneMonitorTally Excluded => new(0, 0, LeftOut: 1);

    // Also where nothing says the scene is monitored now: reported as monitored, it would leave the
    // user waiting for a download that never starts.
    internal static SceneMonitorTally NotMonitored => new(0, 1);

    internal static SceneMonitorTally For(WhisparrAnswer answer)
        => answer.Taken ? new SceneMonitorTally(1, 0) : NotMonitored;

    internal SceneMonitorTally Plus(SceneMonitorTally other)
        => new(Monitored + other.Monitored, Refused + other.Refused, LeftOut + other.LeftOut);
}
