using System.Diagnostics;
using WhisparrSync.Contracts;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

/// <summary>What a scene action answers for what came back.</summary>
internal static class SceneAnswers
{
    internal static SceneActionResult Refused(SceneRefusalKind refusal) => new(refusal, false);

    internal static SceneActionResult Refused(Refusal refusal)
        => new(RefusalFor(refusal.Kind), false, refusal.GoneQualityProfile, refusal.LibraryPath);

    // What the instance then holds is read by the browser's own re-read rather than claimed here.
    internal static SceneActionResult Classified(WhisparrAnswer answered)
        => Refused(RefusalFor(Refusal.OfWrite(answered)));

    internal static SceneRefusalKind RefusalFor(MonitorRefusalKind refusal)
        => refusal switch
        {
            MonitorRefusalKind.None => SceneRefusalKind.None,
            MonitorRefusalKind.NoQualityProfile
                => SceneRefusalKind.InstanceOffersNoQualityProfile,
            MonitorRefusalKind.NoRootFolder => SceneRefusalKind.InstanceOffersNoRootFolder,
            MonitorRefusalKind.NoAgreedRootForThisEntity
                => SceneRefusalKind.NoAgreedRootForThisEntity,
            MonitorRefusalKind.NoRootFolderInThisLibraryPath
                => SceneRefusalKind.NoRootFolderInThisLibraryPath,
            MonitorRefusalKind.ChosenQualityProfileGone => SceneRefusalKind.ChosenQualityProfileGone,
            MonitorRefusalKind.DidNotReachWhisparr => SceneRefusalKind.DidNotReachWhisparr,
            MonitorRefusalKind.InstanceRefused => SceneRefusalKind.InstanceRefused,
            MonitorRefusalKind.AnswerTooLargeToRead => SceneRefusalKind.AnswerTooLargeToRead,
            MonitorRefusalKind.NotConfigured
                or MonitorRefusalKind.CallerMayNotReachThisEntity
                or MonitorRefusalKind.NoIdentityInThisNamespace
                or MonitorRefusalKind.SeveralIdentitiesInThisNamespace
                or MonitorRefusalKind.MetadataSourceNotRead
                or MonitorRefusalKind.InstanceHoldsNoSuchEntity
                or MonitorRefusalKind.InstanceDidNotReportTheChange
                => throw new ArgumentException($"{refusal} is about a studio or performer.", nameof(refusal)),
            _ => throw new UnreachableException(),
        };
}
