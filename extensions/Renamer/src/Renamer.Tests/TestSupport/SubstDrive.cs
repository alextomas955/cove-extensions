using System.ComponentModel;
using System.Diagnostics;

namespace Renamer.Tests.TestSupport;

// Maps a free drive letter to a temp folder. The extension then sees two volumes and takes the cross-volume
// path, on one disk.
public sealed class SubstDrive : IDisposable
{
    public string Root { get; }

    private readonly char _letter;
    private readonly string _backing;
    private bool _mapped;

    public SubstDrive()
    {
        _backing = Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), "renamer-subst-" + Guid.NewGuid().ToString("N"))).FullName;

        // A test in another class can take the letter between the check and the subst call, so a failure tries the next one.
        _letter = MapFreeDriveWithRetry(_backing);
        _mapped = true;
        Root = _letter + ":\\";
    }

    public void Dispose()
    {
        if (_mapped)
        {
            try { Run($"{_letter}: /d"); }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { /* best-effort unmap */ }
            _mapped = false;
        }

        try { Directory.Delete(_backing, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* best-effort cleanup; a leaked temp dir is harmless */ }
    }

    private static char MapFreeDriveWithRetry(string backing)
    {
        var tried = new HashSet<char>();
        Exception? last = null;

        for (int attempt = 0; attempt < 11; attempt++)
        {
            char? candidate = FindFreeDriveLetter(tried);
            if (candidate is null)
            {
                break;
            }

            tried.Add(candidate.Value);
            try
            {
                Run($"{candidate.Value}: \"{backing}\"");
                return candidate.Value;
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
            {
                last = ex;
            }
        }

        throw new InvalidOperationException("No free drive letter available for subst.", last);
    }

    private static char? FindFreeDriveLetter(HashSet<char> exclude)
    {
        var used = DriveInfo.GetDrives()
            .Select(d => char.ToUpperInvariant(d.Name[0]))
            .ToHashSet();

        // High letters first, to stay away from real drives.
        for (char c = 'Z'; c >= 'P'; c--)
        {
            if (!used.Contains(c) && !exclude.Contains(c))
            {
                return c;
            }
        }

        return null;
    }

    private static void Run(string args)
    {
        var psi = new ProcessStartInfo("subst", args)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        using var p = Process.Start(psi)!;
        string stderr = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0)
        {
            throw new InvalidOperationException($"subst {args} failed (exit {p.ExitCode}): {stderr}");
        }
    }
}
