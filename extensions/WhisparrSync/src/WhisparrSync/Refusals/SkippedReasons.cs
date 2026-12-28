using System.Diagnostics;
using System.Globalization;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Providers;

namespace WhisparrSync.Refusals;

/// <summary>
/// How many items a run over a selection skipped for each reason, for the line the run ends on.
/// </summary>
internal sealed class SkippedReasons
{
    private readonly Dictionary<RefusalKind, int> _counts = [];

    internal void Note(RefusalKind refusal) => _counts[refusal] = _counts.GetValueOrDefault(refusal) + 1;

    /// <summary>
    /// The word of the skipped figure, with the reasons after it. The most common one is first. Of two
    /// as common, the one about Whisparr stands before the one about the library.
    /// </summary>
    internal string Words(MetadataSource? source)
    {
        var reasons = _counts
            .OrderByDescending(counted => counted.Value)
            .ThenByDescending(counted => counted.Key)
            .Select(counted => (Count: counted.Value, Reason: ReasonOf(counted.Key, source)))
            .ToList();
        return reasons switch
        {
            [] or [{ Reason.Alone: null }] => "skipped",
            [var only] => $"skipped ({only.Reason.Alone})",
            _ => $"skipped ({string.Join(", ", reasons.Select(counted => string.Create(
                CultureInfo.InvariantCulture, $"{counted.Count:N0} {counted.Reason.AfterACount}")))})",
        };
    }

    // Alone is null for a reason that NotAddedReasons gives a sentence of its own.
    private static (string? Alone, string AfterACount) ReasonOf(RefusalKind refusal, MetadataSource? source)
        => refusal switch
        {
            RefusalKind.InstanceHoldsNoSuchEntity or RefusalKind.WhisparrHasNoEntryForScene
                => (SummaryCounts.NotInWhisparr, SummaryCounts.NotInWhisparr),
            RefusalKind.SceneIsExcluded => ("excluded", "excluded"),
            RefusalKind.WhisparrIsNotMonitoringThisScene => ("not monitored", "not monitored"),
            RefusalKind.NoIdentityInThisNamespace => With($"no {IdOf(source)}"),
            RefusalKind.SeveralIdentitiesInThisNamespace => With($"more than one {IdOf(source)}"),
            RefusalKind.CallerMayNotReachThisEntity => With("no access for your Cove account"),
            RefusalKind.NoQualityProfile => With("no quality profile in Whisparr"),
            RefusalKind.NoRootFolder => With("no root folder in Whisparr"),
            RefusalKind.NoAgreedRootForThisEntity => With("no library path in Whisparr Sync"),
            RefusalKind.NoRootFolderInThisLibraryPath => (null, "with no root folder"),
            RefusalKind.ChosenQualityProfileGone => (null, "with no quality profile"),
            RefusalKind.NotConfigured => ("Whisparr is not connected", "without a connection to Whisparr"),
            RefusalKind.LibraryMayHaveScene => ("maybe in your library", "maybe in your library"),
            RefusalKind.MonitoringChangedSince
                => ("changed after the job was started", "changed after the job was started"),
            RefusalKind.None
                or RefusalKind.DidNotReachWhisparr
                or RefusalKind.InstanceRefused
                or RefusalKind.AnswerTooLargeToRead
                or RefusalKind.MetadataSourceNotRead
                or RefusalKind.InstanceDidNotReportTheChange
                or RefusalKind.ScenesNotAllListed
                or RefusalKind.SourceScenesNotRead
                or RefusalKind.WhisparrAlreadyHoldsThisScene
                or RefusalKind.SceneIsNotExcluded
                or RefusalKind.SceneIsAlreadyExcluded
                or RefusalKind.SceneIsAlreadyInThatState
                => throw new ArgumentException($"No item is skipped for {refusal}.", nameof(refusal)),
            _ => throw new UnreachableException(),
        };

    private static (string Alone, string AfterACount) With(string reason) => (reason, "with " + reason);

    private static string IdOf(MetadataSource? source)
        => source is { } named ? MetadataSourceName.Of(named) + " ID" : "ID";
}
