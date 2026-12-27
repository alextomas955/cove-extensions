using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace Cove.Extensions.Shared.Tests;

public sealed class ProblemResultTests
{
    private static async Task<(int Status, string? ContentType, JsonElement Body)> WriteAsync(IResult result)
    {
        var context = new DefaultHttpContext();
        var body = new MemoryStream();
        context.Response.Body = body;

        await result.ExecuteAsync(context);

        body.Position = 0;
        using var document = JsonDocument.Parse(body);
        return (context.Response.StatusCode, context.Response.ContentType, document.RootElement.Clone());
    }

    [Fact]
    public async Task ABadRequest_WritesItsStatus_AsAProblemDocument_CarryingTheCodeAndTheBound()
    {
        var (status, contentType, body) = await WriteAsync(new BadRequestProblem(
            "TOO_MANY_IDS", "The request named more ids than one call may carry.", max: 1000));

        Assert.Equal(400, status);

        // Cove's own refusal is application/json, so the media type tells the two apart.
        Assert.StartsWith("application/problem+json", contentType, StringComparison.Ordinal);

        Assert.Equal("TOO_MANY_IDS", body.GetProperty("code").GetString());
        Assert.Equal(1000, body.GetProperty("max").GetInt32());
        Assert.Equal(400, body.GetProperty("status").GetInt32());
        Assert.Equal("Bad Request", body.GetProperty("title").GetString());
        Assert.Equal(
            "The request named more ids than one call may carry.", body.GetProperty("detail").GetString());

        Assert.Equal("urn:cove:extension:error:TOO_MANY_IDS", body.GetProperty("type").GetString());
    }

    [Fact]
    public async Task ARefusalWithNoBound_OmitsTheMaxMember()
    {
        var (_, _, body) = await WriteAsync(new BadRequestProblem("INVALID_BODY", "The body did not parse."));

        Assert.False(body.TryGetProperty("max", out _));
    }

    [Fact]
    public async Task AForbidden_WritesTheOneOccurrenceTheGateHas()
    {
        var (status, contentType, body) = await WriteAsync(new ForbiddenProblem());

        Assert.Equal(403, status);
        Assert.StartsWith("application/problem+json", contentType, StringComparison.Ordinal);
        Assert.Equal("FORBIDDEN", body.GetProperty("code").GetString());
        Assert.Equal("Forbidden", body.GetProperty("title").GetString());
    }

    [Fact]
    public async Task AConflict_WritesItsOwnStatusAndCode()
    {
        var (status, contentType, body) = await WriteAsync(
            new ConflictProblem("MIGRATION_PENDING", "A stored conversion has not run yet."));

        Assert.Equal(409, status);
        Assert.StartsWith("application/problem+json", contentType, StringComparison.Ordinal);
        Assert.Equal("MIGRATION_PENDING", body.GetProperty("code").GetString());
        Assert.Equal("Conflict", body.GetProperty("title").GetString());
    }

    [Fact]
    public void EachResult_ReportsItsOwnStatusAndBody_BeforeItIsWritten()
    {
        var conflict = new ConflictProblem("MIGRATION_PENDING", "A stored conversion has not run yet.");

        Assert.Equal(409, conflict.StatusCode);
        Assert.Same(conflict.Problem, conflict.Value);
        Assert.Equal("MIGRATION_PENDING", conflict.Problem.Code);
    }
}
