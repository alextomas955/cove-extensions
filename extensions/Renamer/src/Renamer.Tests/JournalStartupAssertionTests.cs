using Microsoft.EntityFrameworkCore;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests;

public sealed class JournalStartupAssertionTests
{
    [Fact]
    public async Task WithTheJournalTableGone_TheLoadRefuses_NamingTheTableAndTheConsequence()
    {
        // As after a migration that failed, which Cove logs and skips.
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        await db.Database.ExecuteSqlRawAsync("DROP TABLE renamer_revert_rows");
        await db.Database.ExecuteSqlRawAsync("DROP TABLE renamer_revert_batches");

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(
            () => ExtensionHarness.CreateWithSharedContextAsync(db, new RenamerOptions()));

        Assert.Contains("renamer_revert_batches", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("undo", refusal.Message, StringComparison.OrdinalIgnoreCase);
    }
}
