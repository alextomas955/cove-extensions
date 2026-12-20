using Cove.Core.Auth;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using static Cove.Extensions.Shared.Testing.HttpResultUnwrap;

namespace WhisparrSync.Tests.Api;

// Cove runs no forwarded-headers middleware, so behind a reverse proxy the request names the
// proxy's hop to Cove. The webhook URL first offered is built from what the proxy forwarded instead.
public sealed class CallbackDefaultAddressTests : IDisposable
{
    private const string ExtensionId = "com.alextomas955.whisparrsync";

    private readonly ExtensionTables _tables = new();

    public void Dispose() => _tables.Dispose();

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(null, null, "http://localhost:5073")]
    [InlineData("https", "cove.example.test", "https://cove.example.test")]
    [InlineData("https, http", "cove.example.test:8443, cove-internal:5073", "https://cove.example.test:8443")]
    [InlineData(null, "cove.example.test:8080", "http://cove.example.test:8080")]
    [InlineData("ftp", "cove.example.test/elsewhere?x=1", "http://localhost:5073")]
    public async Task TheOfferedWebhookUrlIsTheOneTheProxyForwarded(
        string? forwardedProto, string? forwardedHost, string expectedHost)
    {
        var http = TestRequest.From("http://localhost:5073");
        if (forwardedProto is not null)
        {
            http.Request.Headers["X-Forwarded-Proto"] = forwardedProto;
        }

        if (forwardedHost is not null)
        {
            http.Request.Headers["X-Forwarded-Host"] = forwardedHost;
        }

        var options = new OptionsStore(new FakeStore(), NullLogger.Instance);
        var view = ValueOf<CallbackView>(
            await global::WhisparrSync.WhisparrSync.ReadCallbackStatusAsync(
                http,
                FakePrincipalAccessor.WithPermissions(Permissions.ExtensionsConfigure),
                ExtensionId,
                new CallbackAddressing(
                    options,
                    _tables.Secrets,
                    new HostLockdownPort(null, null),
                    new FixedClock(new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero))),
                TestCt));

        Assert.Equal(expectedHost + "/api/extensions/" + ExtensionId + "/callback", view.RegisteredAddress);
    }
}
