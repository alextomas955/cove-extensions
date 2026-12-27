using WhisparrSync.Whisparr;

namespace WhisparrSync.Linking;

/// <summary>What a run did about the folder Whisparr records one scene at.</summary>
internal enum RelocationAct
{
    /// <summary>Whisparr already records the scene at the folder built for it.</summary>
    AlreadyThere,

    /// <summary>Whisparr did not say where it records the scene, so nothing was sent.</summary>
    NothingToCompare,

    /// <summary>Whisparr accepted the new folder.</summary>
    Moved,

    /// <summary>
    /// Whisparr was asked and did not take it. The scene is still recorded where none of its files are.
    /// </summary>
    Declined,
}

internal sealed record TreeRelocation(RelocationAct Act, WhisparrAnswer<RegisteredScene>? Answer)
{
    // An answer past the read limit does not say whether the scene moved.
    internal bool Refused
        => Act is RelocationAct.Declined
            && Answer?.Outcome is not (WhisparrOutcome.NoAnswer or WhisparrOutcome.TooLarge);

    internal static TreeRelocation NothingToCompare { get; } = new(RelocationAct.NothingToCompare, null);

    internal static TreeRelocation AlreadyThere { get; } = new(RelocationAct.AlreadyThere, null);
}
