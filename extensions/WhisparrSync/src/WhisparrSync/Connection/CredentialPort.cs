using Microsoft.EntityFrameworkCore;

namespace WhisparrSync.Connection;

/// <summary>What a save says about the API key.</summary>
public enum CredentialWriteKind
{
    /// <summary>Leave the stored key as it is.</summary>
    Keep,

    /// <summary>Store the supplied key in place of whatever is there.</summary>
    Replace,

    /// <summary>Remove the stored key.</summary>
    Clear,
}

/// <summary>One save's instruction for the API key.</summary>
/// <remarks>
/// Three signals, not two. A form that submits no key and a form that asks for the key to be removed
/// are different requests.
/// </remarks>
public sealed record CredentialWrite
{
    private CredentialWrite(CredentialWriteKind kind, string? apiKey)
    {
        Kind = kind;
        ApiKey = apiKey;
    }

    public CredentialWriteKind Kind { get; }

    /// <summary>The key to store, present only on <see cref="CredentialWriteKind.Replace"/>.</summary>
    public string? ApiKey { get; }

    public static CredentialWrite Keep { get; } = new(CredentialWriteKind.Keep, null);

    public static CredentialWrite Clear { get; } = new(CredentialWriteKind.Clear, null);

    /// <summary>Stores <paramref name="apiKey"/>, replacing any key already held.</summary>
    /// <exception cref="ArgumentException"><paramref name="apiKey"/> is null, empty or whitespace.</exception>
    public static CredentialWrite Replace(string apiKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        return new CredentialWrite(CredentialWriteKind.Replace, apiKey);
    }

    /// <summary>Reads a submitted key field as one of the three writes.</summary>
    /// <remarks>
    /// The rule that a blank field keeps the stored key lives here and nowhere else. An explicit
    /// removal reaches <see cref="Clear"/> by its own route, not by submitting a blank.
    /// </remarks>
    public static CredentialWrite FromSubmitted(string? apiKey)
        => string.IsNullOrWhiteSpace(apiKey) ? Keep : Replace(apiKey);
}

/// <summary>The stored outbound target, as one value.</summary>
public sealed record WhisparrStoredConnection(string Address, string ApiKey);

/// <summary>Reads and writes the address and API key this extension holds for the Whisparr instance.</summary>
/// <remarks>
/// The key is here rather than in the options blob because Cove's bulk extension-data route returns
/// an extension's stored values whole, to any caller its permission filter admits.
/// <para>
/// Takes DbContext rather than the host's concrete context. The host registers its context
/// resolvable as the base type, so this compiles with no reference to the host's data assembly. One
/// instance wraps one scope's context.
/// </para>
/// </remarks>
internal sealed class CredentialPort(DbContext db)
{
    private const string Key = WhisparrCredentialSchema.ConnectionName;

    /// <summary>The instance and key stored together.</summary>
    /// <remarks>
    /// The pair an outbound request is built from, read in one go, and the only place an outbound
    /// address comes from. Taking the address from the options blob and the key from here would let
    /// a reader observe one from either side of a save that changed both, and post the new key to
    /// the instance the old address names.
    /// <para>
    /// A row carrying no address is not a connection. Nothing is sent for it, and the refusal names
    /// the address as the setting that is missing.
    /// </para>
    /// </remarks>
    public async Task<WhisparrStoredConnection?> ReadConnectionAsync(CancellationToken ct)
    {
        var row = await db.Set<WhisparrCredentialEntity>()
            .AsNoTracking()
            .FirstOrDefaultAsync(credential => credential.Name == Key, ct)
            .ConfigureAwait(false);
        return row is null ? null : new WhisparrStoredConnection(row.Address, row.ApiKey);
    }

    /// <summary>Applies <paramref name="write"/> and <paramref name="address"/> as one commit.</summary>
    /// <remarks>
    /// The address is written whatever the write does to the key, including
    /// <see cref="CredentialWriteKind.Keep"/>: a save that moves the instance and leaves the key
    /// alone would otherwise leave this row naming the instance before it, which is the pair an
    /// outbound request is built from.
    /// </remarks>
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
}
