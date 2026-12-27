using Cove.Core.Auth;

namespace Cove.Extensions.Shared.Tests;

public sealed class EntityAuthorizationTests
{
    private const string Kind = "toy";

    private const string Permission = "toys.read";

    [Fact]
    public async Task OnlyTheIdsThePrincipalHoldsThePermissionOverComeBackAndInTheSuppliedOrder()
    {
        var authz = new RecordingAuthorizationService { Denied = { (Kind, 2), (Kind, 4) } };

        var allowed = await EntityAuthorization.AllowedOnlyAsync(
            authz, Caller(Permission), Kind, Permission, [5, 4, 3, 2, 1], TestContext.Current.CancellationToken);

        Assert.Equal([5, 3, 1], allowed);
        Assert.Equal([(Permission, Kind, 5), (Permission, Kind, 4), (Permission, Kind, 3),
                      (Permission, Kind, 2), (Permission, Kind, 1)], authz.Asked);
    }

    // The wildcard grant is read literally. A helper that expanded it would answer true for a caller
    // whose grant is narrower than the whole library, which drops the per-entity decision.
    [Fact]
    public async Task APrincipalHoldingTheWildcardGetsTheWholeInputWithNoAuthorizationCall()
    {
        var authz = new RecordingAuthorizationService { Denied = { (Kind, 2) } };

        var allowed = await EntityAuthorization.AllowedOnlyAsync(
            authz, Caller(Permissions.All), Kind, Permission, [1, 2], TestContext.Current.CancellationToken);

        Assert.Equal([1, 2], allowed);
        Assert.Empty(authz.Asked);
    }

    [Fact]
    public async Task AnEmptySelectionIsAnsweredWithoutAskingAboutAnything()
    {
        var authz = new RecordingAuthorizationService();

        var allowed = await EntityAuthorization.AllowedOnlyAsync(
            authz, Caller(Permission), Kind, Permission, [], TestContext.Current.CancellationToken);

        Assert.Empty(allowed);
        Assert.Empty(authz.Asked);
    }

    [Fact]
    public void TheCopiedPrincipalCarriesTheCallersGrantsAndIsNotTheSameInstance()
    {
        var caller = Caller(Permission);

        var copied = EntityAuthorization.Snapshot(caller);

        Assert.NotSame(caller, copied);
        Assert.Equal(caller.UserId, copied!.UserId);
        Assert.Equal(caller.Kind, copied.Kind);
        Assert.Contains(Permission, copied.Permissions);
    }

    [Fact]
    public void NoPrincipalCopiesToNoPrincipal()
        => Assert.Null(EntityAuthorization.Snapshot(null));

    private static CovePrincipal Caller(params string[] permissions)
        => FakePrincipalAccessor.WithPermissions(permissions).Current!;
}
