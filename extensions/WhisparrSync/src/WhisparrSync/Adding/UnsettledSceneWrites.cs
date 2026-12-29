namespace WhisparrSync.Adding;

/// <summary>
/// What was asked last of each setting of a scene, while a write of it can still be sent again. A run and
/// a press, or two presses, can change the same scene at the same time, and an older one must not undo a
/// newer one.
/// </summary>
/// <remarks>
/// Every method takes the Whisparr that the scene's id belongs to. A newer press does not stop an older
/// change that Whisparr has not answered yet.
/// </remarks>
internal sealed class UnsettledSceneWrites
{
    private readonly Lock _gate = new();

    private readonly Dictionary<(string Instance, int SceneId, bool IsMonitored), Asked> _asked = [];

    private long _begun;

    /// <summary>How many writes have begun, for <see cref="Withdraw"/>.</summary>
    internal long Begun
    {
        get
        {
            lock (_gate)
            {
                return _begun;
            }
        }
    }

    /// <summary>
    /// Call it before the write is sent, and go on with the write it answers. Older writes of another value
    /// are then not sent again. Where an older write waits for an import, this one has to wait too.
    /// </summary>
    internal SceneWrite Begin(string instance, SceneWrite write)
    {
        lock (_gate)
        {
            var key = (instance, write.SceneId, write.Setting.IsMonitoredFlag);
            _asked.TryGetValue(key, out var asked);
            var followsImport = write.FollowsImport || asked is { FollowsImport: true };
            if (asked is null || asked.Setting != write.Setting)
            {
                asked = _asked[key] = new Asked(write.Setting);
            }

            asked.FollowsImport = followsImport;
            asked.Last = ++_begun;
            asked.Writes.Add(write.Id);
            return write with { FollowsImport = followsImport };
        }
    }

    internal bool IsStillAsked(string instance, SceneWrite write)
    {
        lock (_gate)
        {
            return _asked.TryGetValue((instance, write.SceneId, write.Setting.IsMonitoredFlag), out var asked)
                && asked.Writes.Contains(write.Id);
        }
    }

    /// <summary>The write is not sent again.</summary>
    internal void End(string instance, SceneWrite write)
    {
        lock (_gate)
        {
            var key = (instance, write.SceneId, write.Setting.IsMonitoredFlag);
            if (_asked.TryGetValue(key, out var asked) && asked.Writes.Remove(write.Id) && asked.Writes.Count == 0)
            {
                _asked.Remove(key);
            }
        }
    }

    /// <summary>
    /// For a scene that already is as asked, so that nothing is sent. Older writes of another value are
    /// then not sent again.
    /// </summary>
    /// <param name="begunBefore">What <see cref="Begun"/> was before the scene was read. A write that began
    /// later is newer than what is asked here.</param>
    internal void Withdraw(string instance, int sceneId, SceneSetting asIs, long begunBefore)
    {
        lock (_gate)
        {
            var key = (instance, sceneId, asIs.IsMonitoredFlag);
            if (_asked.TryGetValue(key, out var asked) && asked.Setting != asIs && asked.Last <= begunBefore)
            {
                _asked.Remove(key);
            }
        }
    }

    private sealed class Asked(SceneSetting setting)
    {
        internal SceneSetting Setting => setting;

        internal HashSet<Guid> Writes { get; } = [];

        internal long Last { get; set; }

        internal bool FollowsImport { get; set; }
    }
}
