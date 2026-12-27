using Microsoft.EntityFrameworkCore;

namespace Cove.Extensions.Shared;

/// <summary>A save for code that runs many units of work over one context.</summary>
public static class SavedContext
{
    /// <summary>Saves, then stops tracking every row of the context, also when the save throws.</summary>
    /// <remarks>
    /// Rows a save refused stay changed on the context, so the next save would send them again and
    /// fail on them, or commit a change its caller has already undone. Every tracked row is dropped,
    /// so a caller must hold no other unsaved change on the context.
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
