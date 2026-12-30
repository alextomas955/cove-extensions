using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;

namespace WhisparrSync.Callback;

internal sealed record PresentedCallbackSecret(string Value, CallbackSecretPosition Position);

internal static class CallbackSecret
{
    private const int EntropyBytes = 32;

    /// <summary>
    /// From the cryptographic random source. Base64url, so it needs no escaping in an address or a
    /// header.
    /// </summary>
    public static string Mint()
    {
        Span<byte> entropy = stackalloc byte[EntropyBytes];
        RandomNumberGenerator.Fill(entropy);
        return Base64Url.EncodeToString(entropy);
    }

    /// <summary>
    /// Compared over fixed-width digests, so neither the comparison time nor a length check tells a
    /// caller how much of a guess was right.
    /// </summary>
    public static bool Matches(string? stored, string? presented)
    {
        if (string.IsNullOrEmpty(stored) || string.IsNullOrEmpty(presented))
        {
            return false;
        }

        Span<byte> storedDigest = stackalloc byte[SHA256.HashSizeInBytes];
        Span<byte> presentedDigest = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(Encoding.UTF8.GetBytes(stored), storedDigest);
        SHA256.HashData(Encoding.UTF8.GetBytes(presented), presentedDigest);
        return CryptographicOperations.FixedTimeEquals(storedDigest, presentedDigest);
    }

    /// <summary>
    /// Null when the request presented none. An address the user pasted by hand can carry the
    /// secret only in the query string. The header wins, because a proxy can add to a query string.
    /// </summary>
    public static PresentedCallbackSecret? PresentedIn(
        string? customHeader, string? inAddress)
    {
        if (!string.IsNullOrWhiteSpace(customHeader))
        {
            return new PresentedCallbackSecret(customHeader, CallbackSecretPosition.OutOfBand);
        }

        return string.IsNullOrWhiteSpace(inAddress)
            ? null
            : new PresentedCallbackSecret(inAddress, CallbackSecretPosition.Address);
    }
}

/// <summary>
/// Stored beside the API key and not in the options blob, because Cove's bulk extension-data route
/// returns stored values whole.
/// </summary>
internal sealed class CallbackSecretPort(DbContext db, ILogger<CallbackSecretPort> log)
{
    /// <summary>Null when none has been minted.</summary>
    public async Task<string?> ReadAsync(CancellationToken ct)
    {
        var row = await db.Set<WhisparrCredentialEntity>()
            .AsNoTracking()
            .FirstOrDefaultAsync(secret => secret.Name == WhisparrCredentialSchema.CallbackSecretName, ct)
            .ConfigureAwait(false);

        return row?.ApiKey;
    }

    /// <summary>
    /// The secret stored after the call, which can be one that a concurrent caller inserted.
    /// </summary>
    public async Task<string> EnsureAsync(DateTimeOffset nowUtc, CancellationToken ct)
    {
        if (await ReadAsync(ct).ConfigureAwait(false) is { } held)
        {
            return held;
        }

        var minted = CallbackSecret.Mint();
        db.Set<WhisparrCredentialEntity>().Add(new WhisparrCredentialEntity
        {
            Name = WhisparrCredentialSchema.CallbackSecretName,
            ApiKey = minted,
            UpdatedAtUtcTicks = nowUtc.UtcTicks,
        });

        try
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // The name is the primary key, so a concurrent mint loses this insert. The row that is
            // there is the one deliveries are checked against.
            WhisparrSyncLog.ConcurrentMintLostToAnExistingRow(log);
            db.ChangeTracker.Clear();
            return await ReadAsync(ct).ConfigureAwait(false)
                ?? throw new InvalidOperationException(
                    "The callback secret insert was refused and no stored secret was found afterwards.");
        }

        return minted;
    }
}
