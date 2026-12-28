using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace WhisparrSync.Deleting;

/// <summary>
/// Cove deletes the file of a video after it has reported the video as deleted. Until then the link
/// is a second name for a file that is still there, and is kept.
/// </summary>
internal sealed class FilesLeavingTheDisk(DbContext db, TimeProvider clock)
{
    private const int LongestWaitInSeconds = 60;

    /// <summary>
    /// Waits until Cove has tried to delete every file it means to, and answers whether one is
    /// still to be deleted. A file it could not delete stays on its list, and no job waits for that.
    /// </summary>
    internal async Task<bool> AnyLeftAfterWaitAsync(CancellationToken ct)
    {
        var leaving = db.Set<PendingPhysicalFileDeletion>().AsNoTracking();
        for (var waited = 0; waited < LongestWaitInSeconds; waited++)
        {
            if (!await leaving.AnyAsync(file => file.AttemptCount == 0, ct).ConfigureAwait(false))
            {
                break;
            }

            await Task.Delay(TimeSpan.FromSeconds(1), clock, ct).ConfigureAwait(false);
        }

        return await leaving.AnyAsync(ct).ConfigureAwait(false);
    }

    internal Task<bool> IncludesAsync(string path, CancellationToken ct)
        => db.Set<PendingPhysicalFileDeletion>().AnyAsync(file => file.Path == path, ct);
}
