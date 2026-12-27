using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

internal sealed record CredentialWrite
{
    private CredentialWrite(KeyWriteSignal kind, string? apiKey)
    {
        Kind = kind;
        ApiKey = apiKey;
    }

    public KeyWriteSignal Kind { get; }

    public string? ApiKey { get; }

    public static CredentialWrite Keep { get; } = new(KeyWriteSignal.Keep, null);

    public static CredentialWrite Clear { get; } = new(KeyWriteSignal.Clear, null);

    public static CredentialWrite Replace(string apiKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        return new CredentialWrite(KeyWriteSignal.Replace, apiKey);
    }

    /// <summary>
    /// A blank field keeps the stored key. The user removes the key through <see cref="Clear"/>.
    /// </summary>
    public static CredentialWrite FromSubmitted(string? apiKey)
        => string.IsNullOrWhiteSpace(apiKey) ? Keep : Replace(apiKey);
}

internal sealed record WhisparrStoredConnection(string Address, string ApiKey);

// Address is the rebuilt form. It is present where the key was the reason for the refusal.
internal readonly record struct OutboundResolution(WhisparrBinding? Binding, Uri? Address);

/// <summary>
/// The address and API key of the connected Whisparr. The key is not in the options blob, because
/// Cove's bulk extension-data route returns stored values whole.
/// </summary>
internal sealed class CredentialPort(DbContext db)
{
    private const string Key = WhisparrCredentialSchema.ConnectionName;

    /// <summary>
    /// The address and key together, and the only place a request's address comes from. Null where
    /// the row has no address.
    /// </summary>
    /// <remarks>
    /// Taking the address from the options blob and the key from here could mix the two sides of a
    /// save, and send the new key to the old address.
    /// </remarks>
    public async Task<WhisparrStoredConnection?> ReadConnectionAsync(CancellationToken ct)
    {
        var row = await db.Set<WhisparrCredentialEntity>()
            .AsNoTracking()
            .FirstOrDefaultAsync(credential => credential.Name == Key, ct)
            .ConfigureAwait(false);
        return row is null ? null : new WhisparrStoredConnection(row.Address, row.ApiKey);
    }

    /// <summary>Null where the address or the key is missing.</summary>
    public async Task<WhisparrBinding?> BindingAsync(CancellationToken ct)
        => (await ResolveAsync(ct).ConfigureAwait(false)).Binding;

    public async Task<OutboundResolution> ResolveAsync(CancellationToken ct)
    {
        var held = await ReadConnectionAsync(ct).ConfigureAwait(false);
        var apiKey = held?.ApiKey;

        return WhisparrBinding.TryReadConnection(held?.Address, apiKey, out var baseAddress)
            ? new OutboundResolution(new WhisparrBinding(baseAddress, apiKey), baseAddress)
            : new OutboundResolution(null, baseAddress);
    }

    /// <summary>
    /// One commit. The address is written whatever the write does to the key. A row with an address
    /// and no key sends no request, and the settings page still shows its address.
    /// </summary>
    public async Task ApplyAsync(
        CredentialWrite write, string address, DateTimeOffset nowUtc, CancellationToken ct)
    {
        var rows = db.Set<WhisparrCredentialEntity>();
        var stored = await rows
            .FirstOrDefaultAsync(credential => credential.Name == Key, ct)
            .ConfigureAwait(false);

        if (stored is null)
        {
            if (write.Kind != KeyWriteSignal.Replace && string.IsNullOrWhiteSpace(address))
            {
                return;
            }

            stored = new WhisparrCredentialEntity { Name = Key, ApiKey = "" };
            rows.Add(stored);
        }

        if (write.Kind != KeyWriteSignal.Keep)
        {
            stored.ApiKey = write.ApiKey ?? "";
        }

        stored.Address = address;
        stored.UpdatedAtUtcTicks = nowUtc.UtcTicks;

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }
}
