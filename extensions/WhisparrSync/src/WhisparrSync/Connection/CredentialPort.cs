using Cove.Extensions.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Connection;

// Takes DbContext rather than the host's concrete context. The host registers its context resolvable
// as the base type, so this compiles with no reference to the host's data assembly. One instance
// wraps one scope's context.
internal sealed class CredentialPort(DbContext db) : ICredentialPort
{
    private const string Key = WhisparrCredentialSchema.ConnectionName;

    public async Task<string?> ReadAsync(CancellationToken ct)
    {
        var row = await db.Set<WhisparrCredentialEntity>()
            .AsNoTracking()
            .FirstOrDefaultAsync(credential => credential.Name == Key, ct)
            .ConfigureAwait(false);

        return row?.ApiKey;
    }

    public Task<bool> HasKeyAsync(CancellationToken ct)
        => db.Set<WhisparrCredentialEntity>()
            .AsNoTracking()
            .AnyAsync(credential => credential.Name == Key, ct);

    public async Task<WhisparrStoredConnection?> ReadConnectionAsync(CancellationToken ct)
    {
        var row = await db.Set<WhisparrCredentialEntity>()
            .AsNoTracking()
            .FirstOrDefaultAsync(credential => credential.Name == Key, ct)
            .ConfigureAwait(false);
        return row is null ? null : new WhisparrStoredConnection(row.Address, row.ApiKey);
    }

    public async Task ApplyAsync(
        CredentialWrite write, string address, DateTimeOffset nowUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(write);

        var rows = db.Set<WhisparrCredentialEntity>();
        var stored = await rows
            .FirstOrDefaultAsync(credential => credential.Name == Key, ct)
            .ConfigureAwait(false);

        switch (write.Kind)
        {
            case CredentialWriteKind.Keep:
                // The key is left alone and the address still written: the two travel together, and
                // a row naming the instance before this save is the pair a request would be built from.
                if (stored is not null)
                {
                    stored.Address = address;
                    stored.UpdatedAtUtcTicks = nowUtc.UtcTicks;
                }

                break;

            case CredentialWriteKind.Clear:
                if (stored is not null)
                {
                    rows.Remove(stored);
                }

                break;

            case CredentialWriteKind.Replace when stored is null:
                rows.Add(new WhisparrCredentialEntity
                {
                    Name = Key,
                    ApiKey = write.ApiKey!,
                    Address = address,
                    UpdatedAtUtcTicks = nowUtc.UtcTicks,
                });
                break;

            default:
                stored!.ApiKey = write.ApiKey!;

                // Written with the key, never separately: the two are one outbound value.
                stored.Address = address;
                stored.UpdatedAtUtcTicks = nowUtc.UtcTicks;
                break;
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    // The one entry point for a background path, elevated to System. Under an under-privileged
    // principal, Cove's per-principal query filters return zero rows with no error, which reads as
    // "there is no key" rather than "I could not check".
    public static Task<string?> ReadInSystemScopeAsync(
        IServiceScopeFactory scopes, CancellationToken ct)
        => RunAsSystem.RunInSystemScopeAsync(
            scopes,
            services => new CredentialPort(services.GetRequiredService<DbContext>()).ReadAsync(ct));
}
