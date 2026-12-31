using System.Buffers.Text;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Callback;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Callback;

public sealed class CallbackAddressTests
{
    private const string ExtensionId = "com.alextomas955.whisparrsync";

    // Without this, the tests would agree with any id, one that names no route included.
    [Fact]
    public void TheIdTheseTestsUseIsTheOneTheExtensionShips()
        => Assert.Equal(ExtensionId, ShippedExtension.Manifest.Id);

    [Theory]
    [InlineData("http://cove:5073", "http://cove:5073")]
    [InlineData("https://media.example.com", "https://media.example.com")]
    [InlineData("http://cove:5073/", "http://cove:5073")]
    // The path prefix survives, so a Cove behind a reverse proxy on a subpath still gets a working
    // callback.
    [InlineData("https://media.example.com/cove", "https://media.example.com/cove")]
    [InlineData("https://media.example.com/cove/", "https://media.example.com/cove")]
    [InlineData(
        "https://media.example.com/cove/api/extensions/com.alextomas955.whisparrsync/callback",
        "https://media.example.com/cove")]
    [InlineData(
        "https://media.example.com/cove/api/extensions/com.alextomas955.whisparrsync/callback?s=abc",
        "https://media.example.com/cove")]
    [InlineData(
        "http://host.docker.internal:5073/api/extensions/com.alextomas955.whisparrsync/callback?s=abc",
        "http://host.docker.internal:5073")]
    // A default port reduces to one spelling, so a saved value does not depend on how it was typed.
    [InlineData("http://cove:80/cove", "http://cove/cove")]
    [InlineData("http://cove:80/", "http://cove")]
    [InlineData("http://cove/", "http://cove")]
    [InlineData("https://cove:443", "https://cove")]
    public void TheMergeTakesSchemeHostPortAndPathPrefix(string edited, string expected)
        => Assert.Equal(expected, CallbackAddress.HostPartOf(edited, ExtensionId));

    [Theory]
    [InlineData("http://user:pass@cove:5073/", "http://cove:5073")]
    [InlineData("https://user:pass@media.example.com/cove", "https://media.example.com/cove")]
    [InlineData("http://user@cove:5073", "http://cove:5073")]
    public void AnAddressCarryingCredentialsIsStoredWithoutThem(string edited, string expected)
    {
        var stored = CallbackAddress.HostPartOf(edited, ExtensionId);

        Assert.Equal(expected, stored);
    }

    [Theory]
    [InlineData("http://cove:5073")]
    [InlineData("https://media.example.com/cove/")]
    [InlineData("http://user:pass@cove:5073/")]
    [InlineData("http://cove:80/")]
    [InlineData("https://media.example.com/cove/api/extensions/com.alextomas955.whisparrsync/callback")]
    [InlineData("not-a-url")]
    public void TheMergeIsAFixedPoint(string edited)
    {
        var once = CallbackAddress.HostPartOf(edited, ExtensionId);
        Assert.Equal(once, CallbackAddress.HostPartOf(once, ExtensionId));
    }

    [Theory]
    [InlineData("http://cove:5073")]
    [InlineData("https://media.example.com/cove")]
    public void BothFormsReadBackToTheHostTheyWereBuiltFrom(string host)
    {
        Assert.Equal(host, CallbackAddress.HostPartOf(
            CallbackAddress.WithoutSecret(host, ExtensionId), ExtensionId));
        Assert.Equal(host, CallbackAddress.HostPartOf(
            CallbackAddress.WithoutSecret(host, ExtensionId) + "?s=a-secret", ExtensionId));
    }

    [Theory]
    [InlineData("not-a-url")]
    [InlineData("cove:5073")]
    [InlineData("ftp://cove:5073")]
    [InlineData("file:///etc/passwd")]
    public void AnAddressThatIsNotAnAbsoluteHttpUrlYieldsNoHost(string edited)
        => Assert.Equal("", CallbackAddress.HostPartOf(edited, ExtensionId));

    [Fact]
    public void TheRouteTheAddressNamesIsTheRouteTheExtensionMounts()
        => Assert.Equal(
            "/api/extensions/com.alextomas955.whisparrsync/callback",
            CallbackAddress.RouteFor(ExtensionId));

    // Distinctness only rules out a constant. A counter would pass it too, so the width is checked
    // as well.
    [Fact]
    public void AMintedSecretCarriesTheFullWidthAndTwoMintsDiffer()
    {
        var minted = Enumerable.Range(0, 16).Select(_ => CallbackSecret.Mint()).ToList();

        Assert.Equal(minted.Count, minted.Distinct(StringComparer.Ordinal).Count());
        foreach (var secret in minted)
        {
            Assert.Equal(32, Base64Url.DecodeFromChars(secret).Length);
        }
    }

    // Two requests that find no secret each mint one, and the primary key lets one insert land. The
    // request that loses answers the stored secret, so both use one value.
    [Fact]
    public async Task AMintThatLosesTheInsertAnswersTheSecretAlreadyStored()
    {
        const string storedFirst = "the-other-requests-secret";
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);
        await using var db = host.NewContext();
        db.SavingChanges += (_, _) =>
        {
            using var other = host.NewContext();
            other.Add(new WhisparrCredentialEntity
            {
                Name = WhisparrCredentialSchema.CallbackSecretName,
                ApiKey = storedFirst,
            });
            other.SaveChanges();
        };

        var answered = await new CallbackSecretPort(db, NullLogger<CallbackSecretPort>.Instance)
            .EnsureAsync(DateTimeOffset.UnixEpoch, TestContext.Current.CancellationToken);

        Assert.Equal(storedFirst, answered);
    }

    [Fact]
    public void AMintedSecretMatchesItselfAndNothingElse()
    {
        var secret = CallbackSecret.Mint();

        Assert.True(CallbackSecret.Matches(secret, secret));
        Assert.False(CallbackSecret.Matches(secret, secret[..^1]));
        Assert.False(CallbackSecret.Matches(secret, secret + "x"));
        Assert.False(CallbackSecret.Matches(secret, CallbackSecret.Mint()));
        Assert.False(CallbackSecret.Matches(secret, null));
        Assert.False(CallbackSecret.Matches(secret, ""));
        Assert.False(CallbackSecret.Matches(null, secret));
        Assert.False(CallbackSecret.Matches("", ""));
    }

    // A delivery carries the secret in the custom header, or in the address when the user pasted it
    // by hand.
    [Fact]
    public void TheSecretIsReadFromEveryPositionAndTheHeaderWins()
    {
        Assert.Null(CallbackSecret.PresentedIn(null, null));
        Assert.Null(CallbackSecret.PresentedIn("  ", ""));

        Assert.Equal(
            new PresentedCallbackSecret("in-the-address", CallbackSecretPosition.Address),
            CallbackSecret.PresentedIn(null, "in-the-address"));

        Assert.Equal(
            new PresentedCallbackSecret("in-a-header", CallbackSecretPosition.OutOfBand),
            CallbackSecret.PresentedIn("in-a-header", null));

        // The header wins, so a query string that a proxy appended never classifies the delivery.
        Assert.Equal(
            new PresentedCallbackSecret("in-a-header", CallbackSecretPosition.OutOfBand),
            CallbackSecret.PresentedIn("in-a-header", "in-the-address"));
    }
}
