using Renamer.Execution;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Execution;

public sealed class SourcePathClaimsTests
{
    [Fact]
    public async Task APathNamedOnce_IsAbsent()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        await ExecutorTestSeed.SeedVideoAsync(db, "media", "clip.mkv", "Only");

        var claims = await new CoveRenamerDataPort(db)
            .CountSourcePathClaimsAsync(["media/clip.mkv"]);

        Assert.Empty(claims);
    }

    // The accent matters: the database of Cove changes only the letters a to z when it ignores case.
    [Theory]
    [InlineData("clip")]
    [InlineData("caf\u00e9")]
    public async Task TwoRowsDifferingOnlyInCase_FollowThePlatformRule(string stem)
    {
        string lower = $"{stem}.mkv", capital = $"C{stem[1..]}.mkv";
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        await ExecutorTestSeed.SeedVideoAsync(db, "media", lower, "Lower");
        await ExecutorTestSeed.SeedVideoAsync(db, "Media", capital, "Upper");

        // Observed, because PathOps reads the same flag as the code under test.
        File.WriteAllText(Path.Combine(dir.Root, "probe.mkv"), "probe");
        bool caseInsensitiveVolume = File.Exists(Path.Combine(dir.Root, "PROBE.mkv"));

        var claims = await new CoveRenamerDataPort(db)
            .CountSourcePathClaimsAsync([$"media/{lower}"]);

        if (caseInsensitiveVolume)
        {
            Assert.Equal(2, claims[$"media/{lower}"]);
        }
        else
        {
            Assert.Empty(claims);
        }
    }

    [Fact]
    public async Task AnUnaskedPath_IsAbsentWhateverItsCase()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        await ExecutorTestSeed.SeedVideoAsync(db, "media", "clip.mkv", "Lower");
        await ExecutorTestSeed.SeedVideoAsync(db, "Media", "Clip.mkv", "Upper");

        var claims = await new CoveRenamerDataPort(db)
            .CountSourcePathClaimsAsync(["media/other.mkv"]);

        Assert.Empty(claims);
    }
}
