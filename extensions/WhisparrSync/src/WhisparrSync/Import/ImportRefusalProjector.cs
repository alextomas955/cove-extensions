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
/// A success clears the root it came from, the same file wherever it is listed, and every listing
/// whose cause any import that went through proves gone.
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
    /// which lets a caller skip a write on a delivery that added no information.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="current"/> is null.</exception>
    public static List<ImportRootRefusals> Refuse(
        IReadOnlyList<ImportRootRefusals> current,
        string? root,
        string? path,
        ImportRefusalCause cause)
    {
        ArgumentNullException.ThrowIfNull(current);

        var key = CountsAgainstItsRoot(cause) ? ImportRootRefusals.NormaliseRoot(root) : NoReportedRoot;

        // Built before anything is compared, so both sides carry the entry's own length bound. A
        // path stored shortened would otherwise never match itself.
        var refusal = new ImportRefusalEntry { Path = path ?? "", Cause = cause };
        var existing = current.FirstOrDefault(entry => entry.Root == key);

        if (existing is null)
        {
            return [.. current, new ImportRootRefusals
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
            // cause can still change.
            return listed.Cause == cause
                ? [.. current]
                : Replacing(current, existing with
                {
                    NewestPaths = [.. existing.NewestPaths.Select(entry => entry.Path == refusal.Path
                        ? entry with { Cause = cause }
                        : entry)],
                });
        }

        return Replacing(current, existing with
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
    /// Clears the root's line, removes <paramref name="path"/> from every other line, and removes
    /// every listing whose cause a working import rules out. Answers with an aggregate equal to
    /// <paramref name="current"/> when none of that is listed, so a working setup never writes the
    /// blob to say nothing changed.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="current"/> is null.</exception>
    public static List<ImportRootRefusals> Succeed(
        IReadOnlyList<ImportRootRefusals> current, string? root, string? path)
    {
        ArgumentNullException.ThrowIfNull(current);

        var key = ImportRootRefusals.NormaliseRoot(root);

        // Built so the path carries the stored entry's length bound, as in the refusal fold.
        var taken = new ImportRefusalEntry { Path = path ?? "" }.Path;
        List<ImportRootRefusals> kept = [];
        foreach (var entry in current.Where(entry => entry.Root != key))
        {
            var remaining = entry.NewestPaths
                .Where(listed => listed.Path != taken && !ClearedByAnyImport(listed.Cause))
                .ToList();
            var removed = entry.NewestPaths.Count - remaining.Count;
            if (removed == 0)
            {
                kept.Add(entry);
                continue;
            }

            // A line with no listed path left is dropped with its count. The count's unlisted
            // refusals are older than every listed one and carry no cause to show or to clear by.
            if (remaining.Count > 0)
            {
                kept.Add(entry with
                {
                    CountSinceLastSuccess = Math.Max(entry.CountSinceLastSuccess - removed, remaining.Count),
                    NewestPaths = remaining,
                });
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

    // A cause that holds for every delivery while it lasts, so any import that went through shows
    // it is gone.
    private static bool ClearedByAnyImport(ImportRefusalCause cause)
        => cause is ImportRefusalCause.NoWhisparrRootFolders
            or ImportRefusalCause.NoLibraryFolders
            or ImportRefusalCause.ImportUnavailable;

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
