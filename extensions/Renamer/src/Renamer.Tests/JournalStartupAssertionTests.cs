using Microsoft.EntityFrameworkCore;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests;

public sealed class JournalStartupAssertionTests
{
    [Fact]
    public async Task WithTheJournalTableGone_TheLoadRefuses_NamingTheTableAndTheConsequence()
    {
        // A database that is valid in every other respect and simply has no journal - the state a
        // migration that failed and was logged-and-skipped leaves behind. Dropped rather than never
        // created, because the model this suite runs under contributes the journal to every
        // EnsureCreated, as the host's own does.
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        await db.Database.ExecuteSqlRawAsync("DROP TABLE renamer_revert_rows");
        await db.Database.ExecuteSqlRawAsync("DROP TABLE renamer_revert_batches");

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(
            () => ExtensionHarness.CreateWithSharedContextAsync(db, new RenamerOptions()));

        Assert.Contains("renamer_revert_batches", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("undo", refusal.Message, StringComparison.OrdinalIgnoreCase);
    }
}
