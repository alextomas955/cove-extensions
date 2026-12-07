using WhisparrSync.Connection;

namespace WhisparrSync.Tests.TestSupport;

// Records write arguments, not counts: a counter would pass a handler that wrote the wrong key. The
// arguments say which write kind was applied and with which key.
internal sealed class RecordingCredentialPort : ICredentialPort
{
    private string? _key;
    private string? _address;

    public List<(CredentialWriteKind Kind, string? ApiKey)> Writes { get; } = [];

    public int Reads { get; private set; }

    public RecordingCredentialPort Holding(string apiKey)
    {
        _key = apiKey;
        return this;
    }

    /// <summary>Holds the pair an outbound request is built from.</summary>
    public RecordingCredentialPort Holding(string address, string apiKey)
    {
        _key = apiKey;
        _address = address;
        return this;
    }

    /// <summary>Holds an address with no key, which is a connection half-configured.</summary>
    /// <remarks>
    /// The address and the key share one row, so a case about a missing key states the address here
    /// rather than leaving the row absent, which would be a missing address instead.
    /// </remarks>
    public RecordingCredentialPort HoldingAddressOnly(string address)
    {
        _address = address;
        return this;
    }

    public Task<string?> ReadAsync(CancellationToken ct)
    {
        Reads++;
        return Task.FromResult(_key);
    }

    public Task<bool> HasKeyAsync(CancellationToken ct) => Task.FromResult(_key is not null);

    public Task<WhisparrStoredConnection?> ReadConnectionAsync(CancellationToken ct)
    {
        Reads++;
        // One row holds both columns, so a row exists once either is held and the other reads empty.
        return Task.FromResult(
            _key is not null || _address is not null
                ? new WhisparrStoredConnection(_address ?? "", _key ?? "")
                : null);
    }

    public Task ApplyAsync(
        CredentialWrite write, string address, DateTimeOffset nowUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(write);
        ct.ThrowIfCancellationRequested();

        Writes.Add((write.Kind, write.ApiKey));
        // Written whatever the key write does, as production writes it: the address and the key are
        // one row, so a double that kept them apart could not show a torn pair being impossible.
        _address = address;

        switch (write.Kind)
        {
            case CredentialWriteKind.Replace:
                _key = write.ApiKey!;
                break;
            case CredentialWriteKind.Clear:
                _key = null;
                break;
            case CredentialWriteKind.Keep:
            default:
                break;
        }

        return Task.CompletedTask;
    }
}
