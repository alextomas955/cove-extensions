using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Renamer.Api;

namespace Renamer;

public sealed partial class Renamer
{
    // Not a static or a constant: Id comes from extension.json and throws until Cove has applied it.
    private string RouteBase => "/api/extensions/" + Id;

    // Without a tag the wire document would take the name of whichever process emits it.
    private const string WireTag = "Renamer";

    // Every route declares a permission, because Cove lets any signed-in account call one that declares
    // none. A declared permission covers the route and not the entity: one caller may be limited to part of
    // the library, and only the handler can check that.
    //
    // Every route also has a WithName. It becomes the function name in the generated client, and it must be
    // unique across all installed extensions, so each starts with this extension's name.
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
