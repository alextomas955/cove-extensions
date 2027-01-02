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

    internal bool NamesAMovie => _counts.ContainsKey(RefusalKind.VideoIsMovie);

    internal void Note(RefusalKind refusal, int items = 1)
    {
        if (items > 0)
        {
            _counts[refusal] = _counts.GetValueOrDefault(refusal) + items;
        }
    }

    /// <summary>
    /// The word of the skipped figure, with the reasons after it. The most common one is first. Of two
    /// as common, the one about Whisparr stands before the one about the library.
    /// </summary>
    internal string Words(MetadataSource? source)
    {
        var reasons = _counts
            .OrderByDescending(counted => counted.Value)
            .ThenByDescending(counted => counted.Key)
            .Select(counted => (Count: counted.Value, Reason: ReasonOf(counted.Key, counted.Value, source)))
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
    private static (string? Alone, string AfterACount) ReasonOf(
        RefusalKind refusal, int count, MetadataSource? source)
        => refusal switch
        {
            RefusalKind.InstanceHoldsNoSuchEntity or RefusalKind.WhisparrHasNoEntryForScene
                => (SummaryCounts.NotInWhisparr, SummaryCounts.NotInWhisparr),
            RefusalKind.WhisparrHasNoFileForScene => ("in Whisparr without a file", "in Whisparr without a file"),
            RefusalKind.QualityProfileAllowsNoUpgrades => With("a quality profile that allows no upgrades"),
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
            RefusalKind.DownloadsPaused => ("downloads are paused", "because downloads are paused"),
            RefusalKind.LibraryMayHaveScene => ("maybe in your library", "maybe in your library"),
            RefusalKind.VideoIsMovie => (CountedNoun.Movie.For(count), CountedNoun.Movie.For(count)),
            RefusalKind.None
                or RefusalKind.DidNotReachWhisparr
                or RefusalKind.InstanceRefused
                or RefusalKind.AnswerTooLargeToRead
                or RefusalKind.MetadataSourceNotRead
                or RefusalKind.InstanceDidNotReportTheChange
                or RefusalKind.StartDateHasNoTag
                or RefusalKind.WhisparrAlreadyHoldsThisScene
                or RefusalKind.SceneIsNotExcluded
                or RefusalKind.FileIsAtTheWantedQuality
                or RefusalKind.SceneIsAlreadyExcluded
                or RefusalKind.SceneIsAlreadyInThatState
                => throw new ArgumentException($"No item is skipped for {refusal}.", nameof(refusal)),
            _ => throw new UnreachableException(),
        };

    private static (string Alone, string AfterACount) With(string reason) => (reason, "with " + reason);

    private static string IdOf(MetadataSource? source)
        => source is { } named ? MetadataSourceName.Of(named) + " ID" : "ID";
}
