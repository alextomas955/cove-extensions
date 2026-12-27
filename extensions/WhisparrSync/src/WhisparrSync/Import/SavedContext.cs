using Microsoft.EntityFrameworkCore;

namespace WhisparrSync.Import;

internal static class SavedContext
{
    // One backstop pass runs every record over one context. Rows left on it make each later save
    // slower, and rows a save refused would be sent again, so every later record would fail on
    // them.
    internal static async Task SaveAndForgetAsync(this DbContext db, CancellationToken ct)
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
