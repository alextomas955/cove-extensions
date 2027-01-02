using System.Globalization;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Jobs;

/// <summary>Says in the line of its job which part a sync is in, and how far that part is.</summary>
/// <remarks>
/// Cove counts the units of a job, and those are the entities that the user selected. The browser
/// reads the part and the scenes out of this line, so the words are part of what it relies on.
/// </remarks>
internal sealed class SceneSyncProgress(IJobProgress progress, int scenes)
{
    private int _scenes = scenes;

    private int _added;

    private int _withoutAFile;

    private int _linked;

    private bool _links;

    /// <summary>Whether the run is over more than one studio or performer.</summary>
    internal bool OfSeveral { get; init; }

    /// <summary>The scene had its turn among the adds.</summary>
    internal void Added(bool fileFollows)
    {
        _added++;
        _withoutAFile += fileFollows ? 0 : 1;
        Report();
    }

    internal void StartLinking()
    {
        _links = true;
        Report();
    }

    internal void Linked()
    {
        _linked++;
        Report();
    }

    /// <summary>Takes scenes out of the count that the run does not go on with.</summary>
    internal void Without(int count)
    {
        _scenes -= count;
        Report();
    }

    /// <summary>
    /// Writes the line again. Cove puts the message of a unit in its place when the unit ends.
    /// </summary>
    internal void Report() => progress.Report(Fraction, Line);

    /// <summary>Says a step of the part, after how far the part is.</summary>
    internal void Say(string step) => progress.Report(Fraction, Line is { } line ? line + " " + step : step);

    /// <summary>Says what the run waits for, until it goes on.</summary>
    internal void Wait(string what) => progress.Report(Fraction, what);

    // The library can gain scenes after they were counted, and a scene that was added without a file can have
    // one in another entity.
    private (int Done, int Of) Part
        => _links
            ? (_linked, Math.Max(_linked, _scenes - _withoutAFile))
            : (_added, Math.Max(_added, _scenes));

    private string? Line
        => (_links, Part) switch
        {
            (_, (_, <= 0)) => null,
            (true, var (done, of)) => string.Create(
                CultureInfo.InvariantCulture, $"Linking files, {done:N0} of {CountedNoun.Scene.Counted(of)}."),
            (false, var (done, of)) => string.Create(
                CultureInfo.InvariantCulture, $"Adding scenes, {done:N0} of {of:N0}."),
        };

    // The adds are the first half of the work.
    private double Fraction => ((_links ? 1d : 0d) + (Part is (var done, > 0 and var of) ? done / (double)of : 0d)) / 2d;
}
