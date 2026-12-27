using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Renamer.Api;

namespace Renamer;

public sealed partial class Renamer
{
    // The route prefix mirrors how the host mounts an extension's IApiExtension endpoints:
    // /api/extensions/{id}/…
    //
    // An instance member because Id comes from extension.json: reading a route before the host has
    // applied the manifest throws instead of mounting the endpoints under the wrong id.
    private string RouteBase => "/api/extensions/" + Id;

    // Stated, not inferred: an inferred tag falls back to the entry assembly for a handler that
    // captures nothing, so it would change with the process that emits the wire document.
    private const string WireTag = "Renamer";

    // Each endpoint declares the coarse gate its own handler re-checks. An endpoint carrying none of
    // the SDK's authorization conventions is treated as anonymous, and the host warns at boot naming
    // every such route.
    //
    // Coarse is the most the host can express here. A per-kind check has no endpoint-level
    // equivalent: the kind travels in the request body and the host binds an entity policy to a
    // route value only. A permission policy also admits any caller holding the permission, without
    // seeing role content rules, so a caller restricted to part of the library still reaches these
    // routes and only the handler narrows what comes back.
    //
    // Every route carries a WithName, which is both the ASP.NET endpoint name and the operationId in
    // the emitted document. Endpoint names are case-sensitive and must be unique across the whole
    // host process, which every installed extension shares, so each name is prefixed with this
    // extension's own. Without a name the generator falls back to the method and path, which spells
    // a type RenamerGetOptions as GetApiExtensionsComAlextomas955RenamerOptions and renames it
    // whenever a route moves. A name is therefore part of the published contract: changing one
    // renames a symbol in the generated client.
    public override void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var routes = endpoints.MapGroup(RouteBase).WithTags(WireTag);

        PreviewEndpoints.Map(routes);
        RenameEndpoints.Map(routes);
        UndoEndpoints.Map(routes);
        ScanEndpoints.Map(routes);
        JobStatusEndpoints.Map(routes);
        DestinationRuleEndpoints.Map(routes);
        OptionsEndpoints.Map(routes);
    }
}
