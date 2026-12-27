using Microsoft.EntityFrameworkCore;
using WhisparrSync.Connection;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Connection;

public sealed class CredentialStorageTests
{
    private static readonly DateTimeOffset WrittenAt = new(2026, 8, 30, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // The pair an outbound request is built from. Held in one row so a reader cannot take the
    // address from one store and the key from another and observe one from either side of a save
    // that moved both: that pairing would post the new key to the instance the old address named.
    [Fact]
    public async Task AWriteStoresTheAddressBesideTheKey()
    {
        await using var host = await StartAsync();

        await ApplyAsync(host, CredentialWrite.Replace("key-b"), "http://b:6969");

        Assert.Equal(("http://b:6969", "key-b"), await host.StoredConnectionAsync());
    }

    // An append would leave two keys for one instance with nothing to say which is current. The row
    // is keyed on a fixed name, so the key's value never decides how many rows exist.
    [Theory]
    [InlineData("first-key", "second-key")]
    [InlineData("same-key", "same-key")]
    public async Task ASecondWriteLeavesExactlyOneRow(string first, string second)
    {
        await using var host = await StartAsync();

        await ApplyAsync(host, CredentialWrite.Replace(first));
        await ApplyAsync(host, CredentialWrite.Replace(second));

        Assert.Equal(("", second), await host.StoredConnectionAsync());
    }

    [Fact]
    public async Task AnAddressSavedBeforeAnyKeyIsKept()
    {
        await using var host = await StartAsync();

        await ApplyAsync(host, CredentialWrite.Keep, "http://a:6969");

        Assert.Equal(("http://a:6969", ""), await host.StoredConnectionAsync());
    }

    [Fact]
    public async Task AClearWithNothingStoredIsHarmless()
    {
        await using var host = await StartAsync();

        await ApplyAsync(host, CredentialWrite.Clear);

        Assert.Null(await host.StoredConnectionAsync());
    }

    // The name is persisted data. Changing it leaves every existing install's key stored under a
    // name nothing looks up.
    [Fact]
    public async Task TheRowIsStoredUnderTheNameTheColumnHolds()
    {
        await using var host = await StartAsync();

        await ApplyAsync(host, CredentialWrite.Replace("a-key"));

        await using var db = host.NewContext();
        Assert.Equal("connection", (await db.Set<WhisparrCredentialEntity>().SingleAsync(Ct)).Name);
    }

    // The table can outlive its receipt; a restored database carries the table with no receipt at
    // all. A second application must not fail.
    [Fact]
    public async Task TheMigrationIsCreateIfAbsent()
    {
        await using var host = await StartAsync();
        await ApplyAsync(host, CredentialWrite.Replace("surviving-key"));

        await using var db = host.NewContext();
        await db.Database.ExecuteSqlRawAsync(WhisparrCredentialSchema.Migration001UpSql, Ct);

        Assert.Equal(("", "surviving-key"), await host.StoredConnectionAsync());
    }

    private static Task<WhisparrSyncHost> StartAsync() => WhisparrSyncHost.StartAsync(connected: false);

    private static async Task ApplyAsync(WhisparrSyncHost host, CredentialWrite write, string address = "")
    {
        await using var db = host.NewContext();
        await new CredentialPort(db).ApplyAsync(write, address, WrittenAt, Ct);
    }
}
