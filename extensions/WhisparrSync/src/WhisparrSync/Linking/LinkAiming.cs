using WhisparrSync.Identity;
using WhisparrSync.Paths;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Linking;

/// <summary>Answers which Whisparr a job links files for.</summary>
internal sealed class LinkAiming(LibraryRoots roots, WhisparrTargets targets)
{
    internal const string NothingLinked = "No files were linked.";

    internal static string NothingLinkedSentence(bool markListed)
        => markListed
            ? "No files were linked and the older scenes were not monitored."
            : NothingLinked;

    // Null where no Whisparr is connected any more.
    internal async Task<LinkTarget?> AtAsync(
        string? checkedAddress, string nothingLinked, CancellationToken ct)
        => await targets.ResolveForRunAsync(checkedAddress, ct).ConfigureAwait(false) is { } target
            ? For(target, nothingLinked)
            : null;

    internal LinkTarget For(WhisparrTarget target, string nothingLinked)
        => target.Source is { } source
            ? At(target, source)
            : throw new InvalidOperationException(nothingLinked + " " + RunRefusal.SourceNotRead);

    internal LinkTarget At(WhisparrTarget target, MetadataSource source) => new(target, source, roots.Read());
}
