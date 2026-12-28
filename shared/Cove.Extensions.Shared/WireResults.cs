using System.Reflection;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;

namespace Cove.Extensions.Shared;

/// <summary>An RFC 9457 problem body.</summary>
/// <remarks>
/// The two extra members are declared properties, because schema generation does not see
/// <see cref="ProblemDetails.Extensions"/>.
/// </remarks>
public sealed class ExtensionProblemDetails : ProblemDetails
{
    /// <summary>The token a caller branches on, such as <c>FORBIDDEN</c>. Changing one breaks callers.</summary>
    [JsonPropertyName(Problems.CodeMember)]
    public required string Code { get; init; }

    /// <summary>The limit the request exceeded.</summary>
    [JsonPropertyName(Problems.MaxMember)]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Max { get; init; }
}

public static class Problems
{
    public const string MediaType = "application/problem+json";

    public const string CodeMember = "code";

    public const string MaxMember = "max";

    // An identifier. An http address would promise a page that does not exist.
    private const string TypePrefix = "urn:cove:extension:error:";

    public static ExtensionProblemDetails Create(
        int status, string code, string title, string detail, int? max = null) =>
        new()
        {
            Type = TypePrefix + code,
            Title = title,
            Status = status,
            Detail = detail,
            Code = code,
            Max = max,
        };
}

/// <summary>A result that writes an RFC 9457 problem body.</summary>
/// <remarks>
/// One type for each status, because the wire document is read from a handler's return type.
/// <c>TypedResults.Problem</c> is one type for every status, and its body lacks the two extra members.
/// </remarks>
public abstract class ProblemResultBase
    : IResult,
        IStatusCodeHttpResult,
        IValueHttpResult,
        IValueHttpResult<ExtensionProblemDetails>
{
    private protected ProblemResultBase(ExtensionProblemDetails problem) => Problem = problem;

    public ExtensionProblemDetails Problem { get; }

    public ExtensionProblemDetails? Value => Problem;

    object? IValueHttpResult.Value => Problem;

    public int? StatusCode => Problem.Status;

    public Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        httpContext.Response.StatusCode = Problem.Status ?? StatusCodes.Status500InternalServerError;
        return httpContext.Response.WriteAsJsonAsync(
            Problem, options: null, contentType: Problems.MediaType, httpContext.RequestAborted);
    }

    private protected static void Describe(EndpointBuilder builder, int status)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Metadata.Add(
            new ProducesResponseTypeMetadata(status, typeof(ExtensionProblemDetails), [Problems.MediaType]));
    }
}

public sealed class BadRequestProblem : ProblemResultBase, IEndpointMetadataProvider
{
    public BadRequestProblem(string code, string detail, int? max = null)
        : base(Problems.Create(
            StatusCodes.Status400BadRequest, code, "Bad Request", detail, max))
    { }

    static void IEndpointMetadataProvider.PopulateMetadata(MethodInfo method, EndpointBuilder builder) =>
        Describe(builder, StatusCodes.Status400BadRequest);
}

public sealed class ForbiddenProblem : ProblemResultBase, IEndpointMetadataProvider
{
    public ForbiddenProblem()
        : base(
            Problems.Create(
                StatusCodes.Status403Forbidden,
                "FORBIDDEN",
                "Forbidden",
                "The signed-in user may not perform this action."))
    { }

    static void IEndpointMetadataProvider.PopulateMetadata(MethodInfo method, EndpointBuilder builder) =>
        Describe(builder, StatusCodes.Status403Forbidden);
}

public sealed class ConflictProblem : ProblemResultBase, IEndpointMetadataProvider
{
    public ConflictProblem(string code, string detail)
        : base(Problems.Create(StatusCodes.Status409Conflict, code, "Conflict", detail)) { }

    static void IEndpointMetadataProvider.PopulateMetadata(MethodInfo method, EndpointBuilder builder) =>
        Describe(builder, StatusCodes.Status409Conflict);
}
