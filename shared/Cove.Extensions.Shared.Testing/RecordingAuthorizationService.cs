using System.Globalization;
using Cove.Core.Auth;

namespace Cove.Extensions.Shared.Testing;

/// <summary>
/// An <see cref="IAuthorizationService"/> that records every entity it is asked about. As Cove does, it
/// refuses a caller without the permission, and it refuses the entities a test puts in
/// <see cref="Denied"/>.
/// </summary>
/// <remarks>The members no extension here calls throw, so a path that starts to use one is seen.</remarks>
public sealed class RecordingAuthorizationService : IAuthorizationService
{
    public List<(string Permission, string EntityKind, int EntityId)> Asked { get; } = [];

    public int BatchCalls { get; private set; }

    public CovePrincipal? LastPrincipal { get; private set; }

    public HashSet<(string EntityKind, int EntityId)> Denied { get; } = [];

    public Task<AuthorizationResult> AuthorizeAsync(
        CovePrincipal? principal, string permission, EntityRef? entity, CancellationToken ct)
    {
        LastPrincipal = principal;
        var allowed = principal?.Has(permission) == true;
        if (entity is { } target)
        {
            var id = int.Parse(target.Id, CultureInfo.InvariantCulture);
            Asked.Add((permission, target.Kind, id));
            allowed = allowed && !Denied.Contains((target.Kind, id));
        }

        return Task.FromResult(allowed
            ? AuthorizationResult.Allow()
            : AuthorizationResult.Deny("denied by test", permission));
    }

    public async Task<IReadOnlyList<AuthorizationResult>> AuthorizeManyAsync(
        CovePrincipal? principal, string permission, IReadOnlyList<EntityRef> entities, CancellationToken ct)
    {
        BatchCalls++;

        var results = new List<AuthorizationResult>(entities.Count);
        foreach (var entity in entities)
        {
            results.Add(await AuthorizeAsync(principal, permission, entity, ct));
        }

        return results;
    }

    public AuthorizationResult Authorize(CovePrincipal? principal, string permission, EntityRef? entity = null)
        => throw new NotImplementedException();

    public void Require(CovePrincipal? principal, string permission, EntityRef? entity = null)
        => throw new NotImplementedException();

    public bool Has(CovePrincipal? principal, string permission) => throw new NotImplementedException();
}
