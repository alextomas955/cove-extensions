using Cove.Core.Auth;
using Cove.Core.Entities;
using Microsoft.AspNetCore.Http.HttpResults;
using Renamer.Contracts;
using Renamer.Options;
using Renamer.Tests.TestSupport;
using static Cove.Extensions.Shared.Testing.HttpResultUnwrap;

namespace Renamer.Tests.Api;

public sealed class OrphanedRulesEndpointTests
{
    private static FakePrincipalAccessor Reader() =>
        FakePrincipalAccessor.WithPermissions(Permissions.VideosRead);

    private static Destination Somewhere => Dest.At("/library");

    [Fact]
    public async Task NamesOnlyTheRuleKeysNoEntityAnswersTo()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        // Two studios and one tag exist; the rules also name ids nothing was seeded for.
        db.Add(new Studio { Id = 7, Name = "Kept" });
        db.Add(new Studio { Id = 8, Name = "Also kept" });
        db.Add(new Tag { Id = 30, Name = "Kept tag" });
        await db.SaveChangesAsync();

        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, new RenamerOptions
        {
            StudioDestinations = { [7] = Somewhere, [99] = Somewhere, [8] = Somewhere },
            TagDestinations = { [30] = Somewhere, [4242] = Somewhere },
        });

        var view = Assert.IsType<Ok<OrphanedRulesView>>(
            Unwrap(await ext.OrphanedRulesAsync(Reader()))).Value!;

        Assert.Equal([99], view.Studios);
        Assert.Equal([4242], view.Tags);
    }

    [Fact]
    public async Task EveryRuleStillResolves_ReportsNothing()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        db.Add(new Studio { Id = 7, Name = "Kept" });
        await db.SaveChangesAsync();

        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, new RenamerOptions
        {
            StudioDestinations = { [7] = Somewhere },
        });

        var view = Assert.IsType<Ok<OrphanedRulesView>>(
            Unwrap(await ext.OrphanedRulesAsync(Reader()))).Value!;

        Assert.Empty(view.Studios);
        Assert.Empty(view.Tags);
    }

    [Fact]
    public async Task NoRulesAtAll_ReportsNothing_WithoutQueryingTheLibrary()
    {
        var interceptor = new CommandCountingInterceptor();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync(interceptor);
        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, new RenamerOptions());
        interceptor.ReaderCount = 0;

        var view = Assert.IsType<Ok<OrphanedRulesView>>(
            Unwrap(await ext.OrphanedRulesAsync(Reader()))).Value!;

        Assert.Empty(view.Studios);
        Assert.Empty(view.Tags);
        Assert.Equal(0, interceptor.ReaderCount);
    }
}
