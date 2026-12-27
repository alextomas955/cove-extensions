using Microsoft.EntityFrameworkCore;
using WhisparrSync.Connection;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Connection;

public sealed class CredentialStorageTests
{
    private static readonly DateTimeOffset WrittenAt = new(2026, 8, 30, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Both are in one row, so a read during a save cannot pair the new key with the old address and
    // send the key there.
    [Fact]
    public async Task AWriteStoresTheAddressBesideTheKey()
    {
        await using var host = await StartAsync();

        await ApplyAsync(host, CredentialWrite.Replace("key-b"), "http://b:6969");

        Assert.Equal(("http://b:6969", "key-b"), await host.StoredConnectionAsync());
    }

    // Two rows would leave two keys with nothing to say which is current. The row has a fixed name,
    // so there is only one.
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

    // The name is persisted data. Changing it leaves every stored key under a name nothing looks
    // up.
    [Fact]
    public async Task TheRowIsStoredUnderTheNameTheColumnHolds()
    {
        await using var host = await StartAsync();

        await ApplyAsync(host, CredentialWrite.Replace("a-key"));

        await using var db = host.NewContext();
        Assert.Equal("connection", (await db.Set<WhisparrCredentialEntity>().SingleAsync(Ct)).Name);
    }

    // A restored database can carry the table without the record that the migration ran.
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
