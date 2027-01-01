using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Paths;

namespace WhisparrSync.Import;

/// <summary>
/// Folds one refusal, or one file that was taken, into the stored aggregate: one entry per root,
/// each a count and a few paths.
/// </summary>
/// <remarks>
/// A refusal no root is at fault for is counted under <see cref="NoReportedRoot"/> whichever root
/// reported the file, because a line under a root sends the user to a folder with nothing to
/// change.
/// <para>
/// A file that is taken goes off the list alone. That it was found says nothing about the others of its root,
/// and not about the others of its movie, which can be in several files.
/// </para>
/// <para>A file is listed on one line, under the cause found last.</para>
/// </remarks>
internal static class ImportRefusalProjector
{
    /// <summary>For a path under no root, or a cause that is not a root's fault.</summary>
    public const string NoReportedRoot = "";

    /// <summary>
    /// Answers an aggregate equal to <paramref name="current"/> when nothing changes, so the caller
    /// can skip the write. Where <paramref name="onlyIfListed"/> is true, a path no line lists is
    /// neither listed nor counted.
    /// </summary>
    public static List<ImportRootRefusals> Refuse(
        IReadOnlyList<ImportRootRefusals> current,
        string root,
        ImportRefusalEntry refusal,
        bool onlyIfListed)
    {
        var key = CountsAgainstItsRoot(refusal.Cause) ? PathText.NormaliseRoot(root) : NoReportedRoot;

        // The history check can read an older file at the path after the newer one.
        if (current.SelectMany(entry => entry.NewestPaths).FirstOrDefault(listed => listed.Path == refusal.Path)
                is { Delivery: { } listedDelivery } newer
            && listedDelivery.RecordedAt > refusal.Delivery?.RecordedAt)
        {
            refusal = refusal with { Delivery = listedDelivery, HeldId = newer.HeldId };
        }

        if (onlyIfListed
            && !current.Any(entry => entry.NewestPaths.Any(listed => listed.Path == refusal.Path)))
        {
            return [.. current];
        }

        var others = Without(current, key, listed => listed.Path == refusal.Path);
        var existing = others.FirstOrDefault(entry => entry.Root == key);

        if (existing is null)
        {
            return [.. others, new ImportRootRefusals
            {
                Root = key,
                CountSinceLastSuccess = 1,
                NewestPaths = [refusal],
            }];
        }

        var listed = existing.NewestPaths.FirstOrDefault(entry => entry.Path == refusal.Path);
        if (listed is not null)
        {
            // A path this root already lists is not counted again. Only its cause and the delivery
            // it is run again from can change.
            return listed == refusal
                ? others
                : Replacing(others, existing with
                {
                    NewestPaths = NewestFirst(refusal, existing.NewestPaths.Where(entry => entry != listed)),
                });
        }

        return Replacing(others, existing with
        {
            CountSinceLastSuccess = Incremented(existing.CountSinceLastSuccess),
            NewestPaths = NewestFirst(refusal, existing.NewestPaths),
        });
    }

    /// <summary>
    /// Removes <paramref name="path"/> from every line. Answers an aggregate equal to
    /// <paramref name="current"/> when nothing changes.
    /// </summary>
    public static List<ImportRootRefusals> Succeed(IReadOnlyList<ImportRootRefusals> current, string path)
        => Without(current, key: null, listed => listed.IsOf(path));

    /// <summary>
    /// Removes files that can never arrive. An entry that changed since <paramref name="gone"/> was read stays,
    /// because Whisparr can have got another file at the same path.
    /// </summary>
    public static List<ImportRootRefusals> Forget(
        IReadOnlyList<ImportRootRefusals> current, IReadOnlyCollection<ImportRefusalEntry> gone)
        => Without(current, key: null, gone.Contains);

    /// <summary>
    /// A path <paramref name="shown"/> lists goes only where its cause is still the one shown. A
    /// line keeps the refusals counted since it was shown, and goes when none are left.
    /// </summary>
    public static List<ImportRootRefusals> Dismiss(
        IReadOnlyList<ImportRootRefusals> current, IReadOnlyList<ImportBannerRootLine> shown)
    {
        List<ImportRootRefusals> kept = [];
        foreach (var entry in current)
        {
            if (shown.FirstOrDefault(line => line.Root == entry.Root) is not { } line)
            {
                kept.Add(entry);
                continue;
            }

            List<ImportRefusalEntry> remaining = [.. entry.NewestPaths.Where(listed => !line.NewestPaths.Any(
                path => path.Path == listed.Path && path.Cause == listed.Cause))];
            var count = Math.Max(
                entry.CountSinceLastSuccess - line.CountSinceLastSuccess, remaining.Count);
            if (count > 0)
            {
                kept.Add(entry with { CountSinceLastSuccess = count, NewestPaths = remaining });
            }
        }

        return kept;
    }

    // A line whose listed paths are all gone keeps the count of its older, unlisted refusals. Their
    // causes were not kept, so only a dismiss clears them. The line of the key stays as it is.
    private static List<ImportRootRefusals> Without(
        IReadOnlyList<ImportRootRefusals> current, string? key, Func<ImportRefusalEntry, bool> isOff)
    {
        List<ImportRootRefusals> kept = [];
        foreach (var entry in current)
        {
            var remaining = entry.Root == key
                ? entry.NewestPaths
                : [.. entry.NewestPaths.Where(listed => !isOff(listed))];
            var removed = entry.NewestPaths.Count - remaining.Count;
            if (removed == 0)
            {
                kept.Add(entry);
                continue;
            }

            var count = Math.Max(entry.CountSinceLastSuccess - removed, remaining.Count);
            if (count > 0)
            {
                kept.Add(entry with { CountSinceLastSuccess = count, NewestPaths = remaining });
            }
        }

        return kept;
    }

    private static bool CountsAgainstItsRoot(ImportRefusalCause cause)
        => cause is ImportRefusalCause.NotFoundUnderAnyRoot
            or ImportRefusalCause.AmbiguousCandidates
            or ImportRefusalCause.Unreadable;

    // The history check reads the newest files first. A delivery with no time has just arrived, and a listed
    // entry with none gives way to one that has.
    private static List<ImportRefusalEntry> NewestFirst(
        ImportRefusalEntry refusal, IEnumerable<ImportRefusalEntry> others)
        => [.. others
            .Prepend(refusal)
            .OrderByDescending(entry => entry.Delivery?.RecordedAt
                ?? (entry == refusal ? DateTimeOffset.MaxValue : DateTimeOffset.MinValue))
            .Take(ImportRootRefusals.NewestPathsKept)];

    private static int Incremented(int count) => count == int.MaxValue ? count : count + 1;

    private static List<ImportRootRefusals> Replacing(
        IReadOnlyList<ImportRootRefusals> current, ImportRootRefusals replacement)
        => [.. current.Select(entry => entry.Root == replacement.Root ? replacement : entry)];
}
