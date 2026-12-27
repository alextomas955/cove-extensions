using System.Globalization;
using Cove.Plugins;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Cove.Extensions.Shared.Testing;

/// <summary>
/// Adds the answers written before an extension's handler runs: Cove's <c>401</c> and <c>403</c>, and
/// ASP.NET Core's <c>415</c> and <c>400</c>, which have no body.
/// </summary>
/// <remarks>
/// Endpoint metadata keeps one response for each status, and a <c>403</c> can come from Cove or from the
/// handler. So this changes the document.
/// </remarks>
internal static class HostWrittenResponses
{
    private const string JsonMediaType = "application/json";

    private const string DenialSchemaId = nameof(CoveAuthorizationDenial);

    // Registered by name here, because GetOrCreateSchemaAsync writes one inline copy for each operation.
    internal static async Task RegisterSchemasAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken)
    {
        var denial = await context
            .GetOrCreateSchemaAsync(typeof(CoveAuthorizationDenial), null, cancellationToken)
            .ConfigureAwait(false);

        document.Components ??= new OpenApiComponents();
        document.Components.Schemas ??= new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal);
        document.Components.Schemas[DenialSchemaId] = denial;
    }

    internal static void Apply(OpenApiOperation operation, OpenApiOperationTransformerContext context)
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        var responses = operation.Responses ??= [];

        if (metadata.OfType<CovePermissionRequirementMetadata>().Any())
        {
            // By name, because the document transformer adds the schema after every operation. The reference
            // resolves when the document is serialized.
            var denial = new OpenApiSchemaReference(DenialSchemaId);

            AddJsonBody(
                responses,
                StatusCodes.Status401Unauthorized,
                denial,
                "The Cove host has authentication on and the caller presented no credential. Written by "
                    + "the host; the extension is never reached. A host with authentication off, which is "
                    + "its default, never answers this.");

            const string HostRefusal =
                "The caller does not hold the permission the route declares. Written by the host as "
                    + "application/json; the extension is never reached.";

            AddJsonBody(
                responses,
                StatusCodes.Status403Forbidden,
                denial,
                responses.ContainsKey("403")
                    ? HostRefusal + " The extension's own handler also refuses, as application/problem+json, "
                        + "a caller who may not do what the request asks for. The media type tells the two apart."
                    : HostRefusal);
        }

        if (operation.RequestBody is null)
        {
            return;
        }

        Describe(
            responses,
            StatusCodes.Status415UnsupportedMediaType,
            "The request declared a content type the route does not accept. Written with no body.");

        if (BindsBodyToAParameter(context.Description))
        {
            Describe(
                responses,
                StatusCodes.Status400BadRequest,
                "A request body the framework could not bind is refused here with no body at all, before "
                    + "the handler runs. Where the handler itself refuses the request, the body is the "
                    + "problem document below.");
        }
    }

    // A handler that reads the raw request declares a body too, but has no parameter for it.
    private static bool BindsBodyToAParameter(ApiDescription description)
        => description.ParameterDescriptions.Any(
            parameter => parameter.Source == BindingSource.Body && parameter.ParameterDescriptor is not null);

    // Added beside the handler's own media type for this status, never over it.
    private static void AddJsonBody(
        OpenApiResponses responses, int status, IOpenApiSchema schema, string description)
    {
        var response = Describe(responses, status, description);
        response.Content ??= new Dictionary<string, OpenApiMediaType>(StringComparer.Ordinal);
        response.Content[JsonMediaType] = new OpenApiMediaType { Schema = schema };
    }

    private static OpenApiResponse Describe(OpenApiResponses responses, int status, string description)
    {
        var key = status.ToString(CultureInfo.InvariantCulture);
        if (responses.TryGetValue(key, out var existing) && existing is OpenApiResponse response)
        {
            response.Description = description;
            return response;
        }

        var created = new OpenApiResponse { Description = description };
        responses[key] = created;
        return created;
    }
}
