using WhisparrSync.Connection;

namespace WhisparrSync.Tests.TestSupport;

internal sealed class MintedSecretPort : ICallbackSecretPort
{
    private const string Secret = "9c1f6b2e4a8d0357";

    public Task<string?> ReadAsync(CancellationToken ct) => Task.FromResult<string?>(Secret);

    public Task<string> EnsureAsync(DateTimeOffset nowUtc, CancellationToken ct)
        => Task.FromResult(Secret);
}
