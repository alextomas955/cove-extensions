using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using WhisparrSync.Diagnostics;

namespace WhisparrSync.Linking;

/// <summary>Logs why the file system refused what this extension asked of it.</summary>
/// <remarks>
/// One for each run, delivery and setup reading. A run over a library can be refused at every file, so
/// each cause is logged once. The folder is one this extension composed, and no file name is logged.
/// </remarks>
internal sealed class FileRefusalLog(ILogger<FileRefusalLog> log)
{
    private readonly HashSet<(string Act, string Cause)> _logged = [];

    internal void Note(string act, string? folder, string cause)
    {
        if (_logged.Add((act, cause)))
        {
            WhisparrSyncLog.FileSystemRefused(log, act, folder, cause);
        }
    }

    // errorCode is the platform's own, an errno or a Win32 code.
    internal void Note(string act, string? folder, int errorCode)
        => Note(act, folder, Marshal.GetPInvokeErrorMessage(errorCode));

    // The message of an exception can quote the name of a file. A plain IOException carries the
    // platform's code, and every other type says in its name what was refused.
    internal void Note(string act, string? folder, Exception refusal)
    {
        if (refusal.GetType() == typeof(IOException))
        {
            Note(act, folder, refusal.HResult & 0xFFFF);
        }
        else
        {
            Note(act, folder, refusal.GetType().Name);
        }
    }
}
