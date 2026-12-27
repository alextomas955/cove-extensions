using System.Globalization;
using Cove.Core.Auth;

namespace Cove.Extensions.Shared.Testing;

/// <summary>
/// Refuses a caller without the permission, as Cove does, and the entities in <see cref="Denied"/>. The
/// members no extension calls throw, so a new use of one is seen.
/// </summary>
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
