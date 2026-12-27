using System.Net;
using Cove.Core.Entities;
using WhisparrSync.Contracts;
using WhisparrSync.Providers;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Providers;

// An entity Cove holds no identifier for is looked up by its name, and Whisparr is asked for the
// scenes of the identifier that is found. The names are ones both providers answered when recorded.
public sealed class ProviderNameLookupTests
{
    private const string Id = "44444444-4444-4444-8444-444444444444";

    [Theory]
    [InlineData(false, WhisparrEntityKind.Studio, "Brazzers", "eec95cdd-9f58-4fc7-b7d1-e98786453d27")]
    [InlineData(false, WhisparrEntityKind.Performer, "Mia Malkova", "6a167db8-80b6-485a-841c-8bbaf0292a82")]
    [InlineData(true, WhisparrEntityKind.Studio, "Brazzers", "e3b61b3e-0c20-4bea-9441-b88430ed6317")]
    [InlineData(true, WhisparrEntityKind.Performer, "Mia Malkova", "dcf62cfa-c156-481d-b176-1f061e61546b")]
    public async Task AnEntityIsFoundByItsWholeName(
        bool fromThePornDb, WhisparrEntityKind kind, string name, string found)
    {
        await using var host = await StartAsync(fromThePornDb, kind, name);

        Assert.Equal(MissingRefusalKind.EntityNotInWhisparr, await RefusalAsync(host, kind));
        Assert.Contains(host.Whisparr.Requests, sent => sent.Route == $"{Route(kind)}/{found}/works");
    }

    // Both list several performers named Jessica, and both search on a part of a name.
    [Theory]
    [InlineData(false, WhisparrEntityKind.Performer, "Jessica")]
    [InlineData(false, WhisparrEntityKind.Performer, "Jessic")]
    [InlineData(false, WhisparrEntityKind.Studio, "Brazz")]
    [InlineData(true, WhisparrEntityKind.Performer, "Jessica")]
    [InlineData(true, WhisparrEntityKind.Performer, "Jessic")]
    [InlineData(true, WhisparrEntityKind.Studio, "Brazz")]
    public async Task ANameThatIsNotTheWholeNameOfExactlyOneEntityFindsNone(
        bool fromThePornDb, WhisparrEntityKind kind, string name)
    {
        await using var host = await StartAsync(fromThePornDb, kind, name);

        Assert.Equal(MissingRefusalKind.NoProviderIdForEntity, await RefusalAsync(host, kind));
        Assert.Single(host.Whisparr.Requests, IsLookup);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnAliasIsTriedAfterTheName(bool fromThePornDb)
    {
        await using var host = await StartAsync(
            fromThePornDb, WhisparrEntityKind.Studio, "No Such Studio", "Brazzers");

        Assert.Equal(MissingRefusalKind.EntityNotInWhisparr, await RefusalAsync(host, WhisparrEntityKind.Studio));
        Assert.Equal(2, host.Whisparr.Requests.Count(IsLookup));
    }

    // Read as a name nobody has, a refusal would say Whisparr Sync cannot match the entity. The alias
    // would be asked for next if the search went on. A refused key is told apart, because only a change
    // in Cove's settings clears it.
    [Theory]
    [InlineData(false, WhisparrEntityKind.Studio, HttpStatusCode.Unauthorized, "{}", MissingRefusalKind.ProviderRefusedKey)]
    [InlineData(true, WhisparrEntityKind.Studio, HttpStatusCode.Unauthorized, "{}", MissingRefusalKind.ProviderRefusedKey)]
    [InlineData(false, WhisparrEntityKind.Performer, HttpStatusCode.Forbidden, "{}", MissingRefusalKind.ProviderRefusedKey)]
    [InlineData(true, WhisparrEntityKind.Performer, HttpStatusCode.Forbidden, "{}", MissingRefusalKind.ProviderRefusedKey)]
    [InlineData(
        false, WhisparrEntityKind.Performer, HttpStatusCode.OK,
        """{"errors":[{"message":"not authorized"}],"data":null}""", MissingRefusalKind.ProviderRefusedKey)]
    [InlineData(
        false, WhisparrEntityKind.Studio, HttpStatusCode.OK,
        """{"errors":[{"message":"database is locked"}],"data":null}""", MissingRefusalKind.ProviderUnreachable)]
    [InlineData(
        true, WhisparrEntityKind.Studio, HttpStatusCode.UnprocessableEntity, "{}", MissingRefusalKind.ProviderUnreachable)]
    public async Task ARefusalIsNotReadAsANameNobodyHas(
        bool fromThePornDb, WhisparrEntityKind kind, HttpStatusCode status, string answer, MissingRefusalKind refusal)
    {
        await using var host = await StartAsync(fromThePornDb, kind, "Brazzers", "Brazzers Exxtra");
        host.Whisparr.Answering = sent => IsLookup(sent) ? WhisparrDouble.Json(status, answer) : null;

        Assert.Equal(refusal, await RefusalAsync(host, kind));
        Assert.Single(host.Whisparr.Requests, IsLookup);
        Assert.Single(host.Log.Lines, line => line.Message.Contains(
            status is HttpStatusCode.OK ? "refused the catalogue query" : $"answered {(int)status}",
            StringComparison.Ordinal));
    }

    // The address is a setting, so another server can answer there.
    [Theory]
    [InlineData("[]", MissingRefusalKind.ProviderUnreachable)]
    [InlineData("""{"data":{"queryPerformers":null}}""", MissingRefusalKind.NoProviderIdForEntity)]
    public async Task ASearchOnStashDbThatIsAnsweredWithNoListRefuses(string answer, MissingRefusalKind refusal)
    {
        await using var host = await StartAsync(false, WhisparrEntityKind.Performer, "Mia Malkova");
        host.Whisparr.Answering = sent => IsLookup(sent) ? WhisparrDouble.Json(HttpStatusCode.OK, answer) : null;

        Assert.Equal(refusal, await RefusalAsync(host, WhisparrEntityKind.Performer));
    }

    // Removed in Cove while its page was open.
    [Fact]
    public async Task AStudioThatIsNoLongerInCoveIsNotLookedUp()
    {
        await using var host = await WhisparrSyncHost.StartAsync();

        Assert.Equal(MissingRefusalKind.NoProviderIdForEntity, await RefusalAsync(host, WhisparrEntityKind.Studio));
        Assert.DoesNotContain(host.Whisparr.Requests, IsLookup);
    }

    // ThePornDB orders a search by relevance and answers it in pages. The limit keeps the cost of a
    // common word down.
    [Theory]
    [InlineData(29, MissingRefusalKind.EntityNotInWhisparr, 1)]
    [InlineData(30, MissingRefusalKind.EntityNotInWhisparr, 2)]
    [InlineData(400, MissingRefusalKind.NoProviderIdForEntity, ThePornDbCatalogue.MaxLookupPages)]
    public async Task ASearchOnThePornDbReadsOnUntilTheNameOrItsLimit(
        int listedBefore, MissingRefusalKind refusal, int pages)
    {
        await using var host = await StartAsync(true, WhisparrEntityKind.Studio, "Example");
        for (var at = 0; at < listedBefore; at++)
        {
            host.Whisparr.ProvidersKnow(WhisparrEntityKind.Studio, "Example " + at, Guid.NewGuid().ToString());
        }

        host.Whisparr.ProvidersKnow(WhisparrEntityKind.Studio, "Example", Id);

        Assert.Equal(refusal, await RefusalAsync(host, WhisparrEntityKind.Studio));
        Assert.Equal(
            Enumerable.Range(1, pages).Select(page => $"?q=Example&page={page}"),
            host.Whisparr.Requests.Where(IsLookup).Select(sent => sent.Address.Query));
    }

    private static async Task<WhisparrSyncHost> StartAsync(
        bool fromThePornDb, WhisparrEntityKind kind, string name, params string[] aliases)
    {
        var host = await WhisparrSyncHost.StartAsync();
        if (fromThePornDb)
        {
            host.TakeScenesFromThePornDb();
        }

        await using var db = host.NewContext();
        db.Add(kind == WhisparrEntityKind.Studio
            ? new Studio
            {
                Name = name,
                NameKey = name.ToLowerInvariant(),
                Aliases = [.. aliases.Select(alias => new StudioAlias { Alias = alias })],
            }
            : new Performer { Name = name, IdentityKey = name.ToLowerInvariant() });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return host;
    }

    private static async Task<MissingRefusalKind> RefusalAsync(WhisparrSyncHost host, WhisparrEntityKind kind)
        => (await host.MissingPageAsync(Route(kind))).Refusal;

    private static string Route(WhisparrEntityKind kind) => kind.ToString().ToLowerInvariant();

    private static bool IsLookup(SentRequest sent)
        => sent.Address.Host is "stashdb.org" or "api.theporndb.net";
}
