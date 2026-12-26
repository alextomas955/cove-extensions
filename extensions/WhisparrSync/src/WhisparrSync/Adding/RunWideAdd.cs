using WhisparrSync.Monitoring;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Adding;

/// <summary>What every add of one operation names, whatever it adds.</summary>
/// <remarks>
/// <c>RootFolder</c> is for an add no file decides a root for. <c>RootFolderIsGone</c> says that it
/// was chosen and the instance no longer has it. Only an add that would use it is then refused: one
/// whose files name a root folder of their own can still be sent.
/// </remarks>
internal sealed record RunWideAdd(int QualityProfileId, string RootFolder, bool RootFolderIsGone = false)
{
    internal AddDefaults At(string rootFolder) => new(QualityProfileId, rootFolder);

    internal AddDefaultsResolution WhereNoFileDecides()
        => RootFolderIsGone
            ? AddDefaultsResolution.Refused(
                new Refusal(Contracts.MonitorRefusalKind.ChosenRootFolderGone, RootFolder))
            : AddDefaultsResolution.At(At(RootFolder));

    /// <summary>What the add of one scene names, at the place its own files settled.</summary>
    internal AddDefaultsResolution For(EntityPlacement placement)
        => placement is { RootFolderPath: { } settled, WantsTheRootFolderThatIsGone: false }
            ? AddDefaultsResolution.At(At(settled) with { EntityFolderPath = placement.EntityFolderPath })
            : WhereNoFileDecides();
}

/// <summary>Add is null on a refusal, and Refusal then says why.</summary>
internal sealed record RunWideResolution(RunWideAdd? Add, Refusal Refusal)
{
    internal static RunWideResolution Refused(Refusal refusal) => new(null, refusal);

    internal static RunWideResolution At(RunWideAdd add)
        => new(add, Contracts.MonitorRefusalKind.None);
}
