using Microsoft.EntityFrameworkCore;
using WhisparrSync.Connection;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Connection;

// The table here is created by the shipped migration string and mapped by the shipped model
// configuration, so a change to either reaches these tests. They do not prove the host applies
// the migration against its own database.
public sealed class CredentialStorageTests
{
    // The name the one row is stored under, transcribed from the column rather than computed.
    private const string StoredName = "connection";

    private static readonly DateTimeOffset FirstWriteAt = new(2026, 8, 30, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset SecondWriteAt = new(2026, 8, 30, 10, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task AWriteThenAReadReturnsTheKey()
    {
        using var database = new CredentialDatabase();

        await database.ApplyAsync(CredentialWrite.Replace("first-key"), FirstWriteAt);

        Assert.Equal("first-key", await database.ReadAsync());
    }

    // The pair an outbound request is built from. Held in one row so a reader cannot take the
    // address from one store and the key from another and observe one from either side of a save
    // that moved both: that pairing would post the new key to the instance the old address named.
    [Fact]
    public async Task AWriteStoresTheAddressBesideTheKey()
    {
        using var database = new CredentialDatabase();

        await database.ApplyAsync(CredentialWrite.Replace("key-b"), FirstWriteAt, "http://b:6969");

        Assert.Equal(
            new WhisparrStoredConnection("http://b:6969", "key-b"),
            await database.ReadConnectionAsync());
    }

    // The case the two-store arrangement could not express. A save that moves the instance and
    // leaves the key alone has to move the address this row names, or every later request pairs the
    // stored key with the instance before the move.
    [Fact]
    public async Task AnAddressMovesEvenWhereTheKeyIsKept()
    {
        using var database = new CredentialDatabase();
        await database.ApplyAsync(CredentialWrite.Replace("key-a"), FirstWriteAt, "http://a:6969");

        await database.ApplyAsync(CredentialWrite.Keep, SecondWriteAt, "http://b:6969");

        Assert.Equal(
            new WhisparrStoredConnection("http://b:6969", "key-a"),
            await database.ReadConnectionAsync());
    }

    // An append would leave two keys for one instance with nothing to say which is current. The row
    // is keyed on a fixed name, so the key's value never decides how many rows exist.
    [Theory]
    [InlineData("first-key", "second-key")]
    [InlineData("same-key", "same-key")]
    public async Task ASecondWriteLeavesExactlyOneRow(string first, string second)
    {
        using var database = new CredentialDatabase();

        await database.ApplyAsync(CredentialWrite.Replace(first), FirstWriteAt);
        await database.ApplyAsync(CredentialWrite.Replace(second), SecondWriteAt);

        Assert.Equal(1, await database.CountRowsAsync());
        Assert.Equal(second, await database.ReadAsync());
    }

    // The settings form never receives the key back, so a blank field is the ordinary state of a
    // form saving something else. It must keep the stored key.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ABlankOrAbsentKeyKeepsTheStoredValue(string? submitted)
    {
        using var database = new CredentialDatabase();
        await database.ApplyAsync(CredentialWrite.Replace("kept-key"), FirstWriteAt);

        await database.ApplyAsync(CredentialWrite.FromSubmitted(submitted), SecondWriteAt);

        Assert.Equal("kept-key", await database.ReadAsync());
        Assert.Equal(1, await database.CountRowsAsync());
    }

    // A clear and a blank save are separate instructions. Only the clear destroys a stored key, and
    // it leaves the address.
    [Fact]
    public async Task AnExplicitClearRemovesTheKeyAndKeepsTheAddress()
    {
        using var database = new CredentialDatabase();
        await database.ApplyAsync(CredentialWrite.Replace("doomed-key"), FirstWriteAt, "http://a:6969");

        await database.ApplyAsync(CredentialWrite.Clear, SecondWriteAt, "http://a:6969");

        Assert.Equal(
            new WhisparrStoredConnection("http://a:6969", ""), await database.ReadConnectionAsync());
    }

    [Fact]
    public async Task AnAddressSavedBeforeAnyKeyIsKept()
    {
        using var database = new CredentialDatabase();

        await database.ApplyAsync(CredentialWrite.Keep, FirstWriteAt, "http://a:6969");

        Assert.Equal(
            new WhisparrStoredConnection("http://a:6969", ""), await database.ReadConnectionAsync());
    }

    [Fact]
    public async Task AClearWithNothingStoredIsHarmless()
    {
        using var database = new CredentialDatabase();

        await database.ApplyAsync(CredentialWrite.Clear, FirstWriteAt);

        Assert.Null(await database.ReadAsync());
        Assert.Equal(0, await database.CountRowsAsync());
    }

    [Fact]
    public async Task AReplacementRecordsTheInstantItWasWritten()
    {
        using var database = new CredentialDatabase();
        await database.ApplyAsync(CredentialWrite.Replace("first-key"), FirstWriteAt);

        await database.ApplyAsync(CredentialWrite.Replace("second-key"), SecondWriteAt);

        Assert.Equal(SecondWriteAt.UtcTicks, await database.UpdatedAtUtcTicksAsync());
    }

    // The name is persisted data. Changing it leaves every existing install's key stored under a
    // name nothing looks up.
    [Fact]
    public async Task TheRowIsStoredUnderTheNameTheColumnHolds()
    {
        using var database = new CredentialDatabase();

        await database.ApplyAsync(CredentialWrite.Replace("a-key"), FirstWriteAt);

        Assert.Equal([StoredName], await database.StoredNamesAsync());
    }

    // The table can outlive its receipt; a restored database carries the table with no receipt at
    // all. A second application must not fail.
    [Fact]
    public async Task TheMigrationIsCreateIfAbsent()
    {
        using var database = new CredentialDatabase();
        await database.ApplyAsync(CredentialWrite.Replace("surviving-key"), FirstWriteAt);

        await database.ApplyMigrationAsync();

        Assert.Equal("surviving-key", await database.ReadAsync());
    }

    [Fact]
    public void AReplacementWithNoKeyIsRefused()
        => Assert.Throws<ArgumentException>(() => CredentialWrite.Replace("   "));

    // Each operation takes a port over a context of its own, so a read never answers out of the
    // tracker of the write before it.
    private sealed class CredentialDatabase : IDisposable
    {
        private readonly ExtensionTables _tables = new();

        /// <summary>Re-applies the create-if-absent statement.</summary>
        public async Task ApplyMigrationAsync()
        {
            await using var context = _tables.NewContext();
            await context.Database.ExecuteSqlRawAsync(
                WhisparrCredentialSchema.Migration001UpSql, TestContext.Current.CancellationToken);
        }

        public async Task<string?> ReadAsync()
            => (await ReadConnectionAsync())?.ApiKey;

        public Task ApplyAsync(CredentialWrite write,
            DateTimeOffset nowUtc,
            string address = "")
            => _tables.NewCredentials().ApplyAsync(
                write, address, nowUtc, TestContext.Current.CancellationToken);

        public Task<WhisparrStoredConnection?> ReadConnectionAsync()
            => _tables.NewCredentials().ReadConnectionAsync(TestContext.Current.CancellationToken);

        public async Task<int> CountRowsAsync()
        {
            await using var context = _tables.NewContext();
            return await context.Set<WhisparrCredentialEntity>()
                .CountAsync(TestContext.Current.CancellationToken);
        }

        public async Task<long> UpdatedAtUtcTicksAsync()
        {
            await using var context = _tables.NewContext();
            var row = await context.Set<WhisparrCredentialEntity>()
                .SingleAsync(TestContext.Current.CancellationToken);
            return row.UpdatedAtUtcTicks;
        }

        public async Task<List<string>> StoredNamesAsync()
        {
            await using var context = _tables.NewContext();
            return await context.Set<WhisparrCredentialEntity>()
                .Select(row => row.Name)
                .ToListAsync(TestContext.Current.CancellationToken);
        }

        public void Dispose() => _tables.Dispose();
    }
}
