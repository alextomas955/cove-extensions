using WhisparrSync.Contracts;
using WhisparrSync.Options;

namespace WhisparrSync.Import;

/// <summary>
/// Folds one refusal, or one root's success, into the per-root aggregate the options blob carries.
/// </summary>
/// <remarks>
/// The output is one entry per root, each a count and at most
/// <see cref="ImportRootRefusals.NewestPathsKept"/> paths. That is a fixed size, not a cap on
/// something that grows.
/// <para>
/// Entries are keyed through <see cref="ImportRootRefusals.NormaliseRoot"/>, so two spellings of
/// one root that differ only by a trailing separator are one entry.
/// </para>
/// <para>
/// A refusal no Whisparr root is at fault for is counted under <see cref="NoReportedRoot"/>
/// whichever root reported the file, because a line under a root sends the reader to a folder with
/// nothing to change.
/// </para>
/// <para>
/// A success clears the root it came from and the same file wherever it is listed. A refusal for
/// a setup cause stays listed after the setup is fixed, because fixing it takes no file in.
/// </para>
/// <para>
/// A file is listed on one line, under the cause found last. A refusal takes the file off any
/// other line, so a file whose cause moves it to another line is not listed or counted twice.
/// </para>
/// </remarks>
public static class ImportRefusalProjector
{
    /// <summary>
    /// The key a refusal is counted under when no root contained the reported path, or when its
    /// cause is not a root's fault.
    /// </summary>
    /// <remarks>Blank, which no reported root normalises to.</remarks>
    public const string NoReportedRoot = "";

    /// <summary>
    /// <paramref name="current"/> with <paramref name="path"/> counted against
    /// <paramref name="root"/>, which is blank for <see cref="NoReportedRoot"/>.
    /// </summary>
    /// <remarks>
    /// Answers with an aggregate equal to <paramref name="current"/> when the fold changes nothing,
    /// which lets a caller skip a write on a delivery that added no information. Where
    /// <paramref name="onlyIfListed"/> is true, a path no line lists is neither listed nor counted.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="current"/> is null.</exception>
    public static List<ImportRootRefusals> Refuse(
        IReadOnlyList<ImportRootRefusals> current,
        string? root,
        string? path,
        ImportRefusalCause cause,
        ImportRefusalDelivery? delivery = null,
        bool onlyIfListed = false)
    {
        ArgumentNullException.ThrowIfNull(current);

        var key = CountsAgainstItsRoot(cause) ? ImportRootRefusals.NormaliseRoot(root) : NoReportedRoot;

        // Built before anything is compared, so both sides carry the entry's own length bound. A
        // path stored shortened would otherwise never match itself.
        var refusal = new ImportRefusalEntry { Path = path ?? "", Cause = cause, Delivery = delivery };
        if (onlyIfListed
            && !current.Any(entry => entry.NewestPaths.Any(listed => listed.Path == refusal.Path)))
        {
            return [.. current];
        }

        var others = OffOtherLines(current, key, refusal.Path);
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
            // A path this root already lists neither lengthens the list nor counts again. Only its
            // cause and the delivery it is run again from can still change.
            return listed == refusal
                ? others
                : Replacing(others, existing with
                {
                    NewestPaths = [.. existing.NewestPaths.Select(entry => entry.Path == refusal.Path
                        ? refusal
                        : entry)],
                });
        }

        return Replacing(others, existing with
        {
            CountSinceLastSuccess = Incremented(existing.CountSinceLastSuccess),
            NewestPaths = NewestFirst(refusal, existing),
        });
    }

    /// <summary>
    /// <paramref name="current"/> after <paramref name="path"/> under <paramref name="root"/> was
    /// imported or found already held.
    /// </summary>
    /// <remarks>
    /// Clears the root's line and removes <paramref name="path"/> from every other line. Where
    /// <paramref name="clearsItsRoot"/> is false, the root's line loses only that path too. Answers
    /// with an aggregate equal to <paramref name="current"/> when neither is listed, so a working
    /// setup never writes the blob to say nothing changed.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="current"/> is null.</exception>
    public static List<ImportRootRefusals> Succeed(
        IReadOnlyList<ImportRootRefusals> current, string? root, string? path, bool clearsItsRoot = true)
    {
        ArgumentNullException.ThrowIfNull(current);

        var key = clearsItsRoot ? ImportRootRefusals.NormaliseRoot(root) : null;

        // Built so the path carries the stored entry's length bound, as in the refusal fold.
        var taken = new ImportRefusalEntry { Path = path ?? "" }.Path;
        return [.. OffOtherLines(current, key, taken).Where(entry => entry.Root != key)];
    }

    /// <summary><paramref name="current"/> without the refusals <paramref name="shown"/> lists.</summary>
    /// <remarks>
    /// A listed path goes only where its cause is still the one shown. A line keeps the refusals
    /// counted since it was shown, and goes when none are left.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public static List<ImportRootRefusals> Dismiss(
        IReadOnlyList<ImportRootRefusals> current, IReadOnlyList<ImportBannerRootLine> shown)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(shown);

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

    // current with path off every line but key's, or off every line where key is null. A line whose listed paths are all gone keeps the
    // count of its older, unlisted refusals. Their causes were not kept, so only a success from its
    // root or a dismiss clears them.
    private static List<ImportRootRefusals> OffOtherLines(
        IReadOnlyList<ImportRootRefusals> current, string? key, string path)
    {
        List<ImportRootRefusals> kept = [];
        foreach (var entry in current)
        {
            var remaining = entry.Root == key
                ? entry.NewestPaths
                : [.. entry.NewestPaths.Where(listed => listed.Path != path)];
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

    // Whether the path came from a root the reader configured, so its line names that root.
    private static bool CountsAgainstItsRoot(ImportRefusalCause cause)
        => cause is ImportRefusalCause.NotFoundUnderAnyRoot
            or ImportRefusalCause.AmbiguousCandidates
            or ImportRefusalCause.Unreadable
            or ImportRefusalCause.NotPlacedInLibrary;

    // The accumulator is the size the entry holds and stops when full, so the older paths are never
    // gathered into a longer collection first.
    private static List<ImportRefusalEntry> NewestFirst(
        ImportRefusalEntry newest, ImportRootRefusals existing)
    {
        var kept = new List<ImportRefusalEntry>(ImportRootRefusals.NewestPathsKept) { newest };
        foreach (var older in existing.NewestPaths)
        {
            if (kept.Count == ImportRootRefusals.NewestPathsKept)
            {
                break;
            }

            kept.Add(older);
        }

        return kept;
    }

    // Saturates rather than overflowing.
    private static int Incremented(int count) => count == int.MaxValue ? count : count + 1;

    private static List<ImportRootRefusals> Replacing(
        IReadOnlyList<ImportRootRefusals> current, ImportRootRefusals replacement)
        => [.. current.Select(entry => entry.Root == replacement.Root ? replacement : entry)];
}
