using Renamer.Planner;

using static Renamer.Planner.PathOps;

namespace Renamer.Execution;

// The only code that deletes a folder. Call it only after the save succeeded, because a failed save moves the
// file back. An undo does not make the folder again, so it then leaves the file where it is.
public static class EmptySourceFolderCleaner
{
    // Warning is null when the folder simply does not qualify.
    public static (bool Removed, string? Warning) TryRemoveIfEmpty(
        string sourceDirFwd, IReadOnlyList<string> libraryRoots)
    {
        string native = ToNative(sourceDirFwd);

        if (!Directory.Exists(native))
        {
            return (false, null);
        }

        if (IsRootOrParentless(native))
        {
            return (false, null);
        }

        // New files arrive in a library path.
        if (libraryRoots.Any(root => PathConfinement.IsUnderRoot(root, sourceDirFwd)))
        {
            return (false, null);
        }

        // A link's target can lie outside the library.
        if (IsLink(native) is not false)
        {
            return (false, null);
        }

        try
        {
            if (Directory.EnumerateFileSystemEntries(native).Any())
            {
                return (false, null);
            }

            // Not recursive: another program can add a file after the check above.
            Directory.Delete(native, recursive: false);
            return (true, null);
        }
        catch (DirectoryNotFoundException)
        {
            return (false, null);
        }
        catch (IOException ex)
        {
            return (false, $"empty-folder cleanup skipped: {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            return (false, $"empty-folder cleanup skipped: {ex.Message}");
        }
    }

    private static bool IsRootOrParentless(string nativeDir)
    {
        string? parent = Path.GetDirectoryName(nativeDir);
        if (string.IsNullOrEmpty(parent))
        {
            return true;
        }

        string? root = Path.GetPathRoot(nativeDir);
        return !string.IsNullOrEmpty(root)
            && string.Equals(
                NormalizeSlash(nativeDir).TrimEnd('/'),
                NormalizeSlash(root).TrimEnd('/'),
                PathsIgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    // Null when that cannot be read, which the caller treats as a link.
    private static bool? IsLink(string nativeDir)
    {
        try
        {
            return new DirectoryInfo(nativeDir).LinkTarget is not null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
