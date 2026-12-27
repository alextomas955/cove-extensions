using Microsoft.EntityFrameworkCore;

namespace Cove.Extensions.Shared;

public static class SavedContext
{
    /// <summary>Saves, then stops tracking every row, also when the save throws.</summary>
    /// <remarks>
    /// Rows of a refused save stay tracked, and the next save would send them again. The caller must hold no
    /// other unsaved change on the context.
    /// </remarks>
    public static async Task SaveAndForgetAsync(this DbContext db, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }
}
