using WhisparrSync.Whisparr;

namespace WhisparrSync.Linking;

/// <summary>The files one import carries, and what was left out on the way to them.</summary>
/// <remarks>
/// <c>Entries</c> is empty where every file was left out. <c>Unread</c> is a file Whisparr gave no answer
/// about, which a later try may get.
/// </remarks>
internal sealed record ImportBatch(
    IReadOnlyList<FileToAttach> Entries, int LeftUnderAnotherRoot, int NotRead, bool Unread);
