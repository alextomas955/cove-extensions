using System.Text.Json;
using System.Text.Json.Serialization;
using Cove.Plugins;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using Xunit;

namespace Cove.Extensions.Shared.Testing;

/// <summary>
/// Emits an extension's OpenAPI document from its registered routes and compares it with the committed
/// copy. Set <c>COVE_WIRE_DOC_UPDATE=1</c> to rewrite that copy.
/// </summary>
public abstract class ExtensionOpenApiDocumentTests
{
    // AddOpenApi registers its provider keyed by this name.
    private const string DocumentName = "v1";

    // Without these the title comes from the entry assembly, which is the test runner.
    private const string PinnedTitle = "cove extension wire contract";
    private const string PinnedVersion = "1.0.0";

    private const string DocumentDescription =
        "The HTTP surface one Cove extension adds to its host. Every route is mounted under "
        + "/api/extensions/<extension id> and is reached same-origin from the host page.";

    private const string BearerScheme = "coveBearer";

    public const string UpdateVariable = "COVE_WIRE_DOC_UPDATE";

    private const string DocumentSubPath = "wire/openapi.json";

    protected abstract IApiExtension CreateExtension();

    /// <summary>
    /// Registers what the route handlers take as services. Without a registration the binding reads a
    /// parameter as a second body and throws. No handler runs, so a factory may return null.
    /// </summary>
    protected virtual void ConfigureBindingServices(IServiceCollection services) { }

    [Fact]
    public async Task MatchesTheCommittedWireDocument()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        ConfigureBindingServices(builder.Services);
        builder.Services.AddRouting();
        builder.Services.AddOpenApi(DocumentName, options =>
        {
            // The handler's return type cannot say what is answered before it runs.
            options.AddOperationTransformer((operation, operationContext, _) =>
            {
                HostWrittenResponses.Apply(operation, operationContext);
                return Task.CompletedTask;
            });
            options.AddDocumentTransformer(async (document, documentContext, cancellationToken) =>
            {
                await HostWrittenResponses
                    .RegisterSchemasAsync(document, documentContext, cancellationToken)
                    .ConfigureAwait(false);

                document.Info ??= new OpenApiInfo();
                document.Info.Title = PinnedTitle;
                document.Info.Version = PinnedVersion;
                document.Info.Description = DocumentDescription;

                document.Servers = [new OpenApiServer { Url = "/", Description = "The Cove host." }];

                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>(
                    StringComparer.Ordinal);
                document.Components.SecuritySchemes[BearerScheme] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    Description =
                        "Issued by the Cove host and attached by its own authenticated fetch. "
                        + "Required only where the host has authentication turned on, which is not "
                        + "its default; where it is on, a caller without one is refused by the host "
                        + "before the extension is reached.",
                };
                // Two alternatives, because authentication in Cove is a setting. The empty requirement alone
                // would tell a generated client that it never needs the token.
                document.Security =
                [
                    new OpenApiSecurityRequirement
                    {
                        [new OpenApiSecuritySchemeReference(BearerScheme, document)] = [],
                    },
                    [],
                ];
            });
        });

        // The default also reads numbers from strings, and the document would then declare every number as
        // a number or a string.
        builder.Services.ConfigureHttpJsonOptions(
            options => options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict);

        var app = builder.Build();
        var extension = CreateExtension();
        extension.MapEndpoints(app);

        // Until the app starts the data source is empty, and the document would have no paths.
        await app.StartAsync();

        var routes = app.Services
            .GetRequiredService<EndpointDataSource>()
            .Endpoints.OfType<RouteEndpoint>()
            .ToList();

        Assert.NotEmpty(routes);

        var provider = app.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>(DocumentName);
        var document = await provider.GetOpenApiDocumentAsync(CancellationToken.None);

        var operations = document.Paths
            .Where(path => path.Value.Operations is not null)
            .SelectMany(path => path.Value.Operations!.Select(
                entry => (Path: path.Key, Method: entry.Key, Operation: entry.Value)))
            .ToList();

        Assert.Equal(routes.Count, operations.Count);

        var withoutResponseSchema = operations
            .Where(entry => entry.Operation.Responses?.Values
                .Any(response => response.Content is { Count: > 0 }) != true)
            .Select(entry => $"{entry.Method} {entry.Path}")
            .ToList();

        Assert.Empty(withoutResponseSchema);

        // An unresolved scheme reference serializes as an empty requirement, so its id is checked against the
        // schemes the document declares.
        var security = document.Security ?? [];
        Assert.Equal(2, security.Count);
        var referenced = security[0].Keys.Select(key => key.Reference?.Id).ToList();
        Assert.Equal([BearerScheme], referenced);
        var declared = document.Components?.SecuritySchemes?.Keys ?? [];
        Assert.All(referenced, id => Assert.Contains(id, declared, StringComparer.Ordinal));
        Assert.Empty(security[1]);

        var writer = new StringWriter();
        document.SerializeAsV31(new OpenApiJsonWriter(writer));
        var json = NormalizeForCommit(writer.ToString());

        var (path, relativePath) = ResolveDocumentPath(extension.Id);

        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            await File.WriteAllTextAsync(path, json);
            return;
        }

        Assert.True(
            File.Exists(path),
            $"No committed wire document at {relativePath}. Re-run with {UpdateVariable}=1 to write it.");

        Assert.Equal((await File.ReadAllTextAsync(path)).ReplaceLineEndings("\n"), json);
    }

    [Fact]
    public void EveryResponsePropertyIsCamelCase()
    {
        using var document = CommittedDocument();
        var offenders = new List<string>();
        var names = 0;

        foreach (var schema in Schemas(document))
        {
            if (!schema.Value.TryGetProperty("properties", out var properties))
            {
                continue;
            }

            foreach (var property in properties.EnumerateObject())
            {
                names++;
                if (!IsCamelCase(property.Name))
                {
                    offenders.Add($"{schema.Name}.{property.Name}");
                }
            }
        }

        Assert.NotEqual(0, names);
        Assert.Empty(offenders);
    }

    [Fact]
    public void EveryEnumValueIsCamelCase()
    {
        using var document = CommittedDocument();
        var offenders = new List<string>();
        var values = 0;

        foreach (var schema in Schemas(document))
        {
            if (!schema.Value.TryGetProperty("enum", out var members))
            {
                continue;
            }

            foreach (var member in members.EnumerateArray())
            {
                // A nullable enum carries a null beside its names, which has no spelling to check.
                if (member.ValueKind == JsonValueKind.Null)
                {
                    continue;
                }

                values++;
                var name = member.GetString()!;
                if (!IsCamelCase(name))
                {
                    offenders.Add($"{schema.Name}.{name}");
                }
            }
        }

        Assert.NotEqual(0, values);
        Assert.Empty(offenders);
    }

    // Without a tag of its own an operation gets the entry assembly's name, which is the test runner.
    [Fact]
    public void EveryOperationStatesTheWireTag()
    {
        var wireTag = CreateExtension().GetType().Name;
        using var document = CommittedDocument();
        var untagged = new List<string>();
        var operations = 0;

        foreach (var path in document.RootElement.GetProperty("paths").EnumerateObject())
        {
            foreach (var method in path.Value.EnumerateObject())
            {
                operations++;
                var stated = method.Value.TryGetProperty("tags", out var tags)
                    && tags.EnumerateArray().Any(tag => tag.GetString() == wireTag);

                if (!stated)
                {
                    untagged.Add($"{method.Name} {path.Name}");
                }
            }
        }

        Assert.NotEqual(0, operations);
        Assert.Empty(untagged);
    }

    // A JsonElement is unusable once its document is disposed, so the caller keeps the document.
    private static List<JsonProperty> Schemas(JsonDocument document)
        => document.RootElement
            .GetProperty("components")
            .GetProperty("schemas")
            .EnumerateObject()
            .ToList();

    private JsonDocument CommittedDocument()
        => JsonDocument.Parse(File.ReadAllText(CommittedDocumentPath(CreateExtension().Id)));

    // Not compared with a naming policy's output, which a name the policy leaves alone would always match.
    private static bool IsCamelCase(string name)
        => name.Length > 0 && char.IsLower(name[0]) && name.All(char.IsLetterOrDigit);

    // StringWriter writes the line break of the operating system.
    private static string NormalizeForCommit(string serialized)
    {
        Assert.NotEmpty(serialized);

        // A description from a multi-line doc comment holds the source file's line break, escaped.
        return serialized.ReplaceLineEndings("\n").Replace("\\r\\n", "\\n", StringComparison.Ordinal);
    }

    public static string CommittedDocumentPath(string extensionId) => ResolveDocumentPath(extensionId).Absolute;

    // Walks up, because the depth of the test output below the repo root varies.
    private static (string Absolute, string Relative) ResolveDocumentPath(string extensionId)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var catalogPath = Path.Combine(directory.FullName, "extensions", "catalog.json");
            if (!File.Exists(catalogPath))
            {
                continue;
            }

            using var catalog = JsonDocument.Parse(File.ReadAllText(catalogPath));
            var entries = catalog.RootElement.GetProperty("extensions").EnumerateArray().ToList();
            foreach (var entry in entries)
            {
                if (entry.GetProperty("id").GetString() != extensionId)
                {
                    continue;
                }

                var relative = $"{entry.GetProperty("path").GetString()}/{DocumentSubPath}";
                return (Path.Combine(directory.FullName, relative.Replace('/', Path.DirectorySeparatorChar)), relative);
            }

            throw new InvalidOperationException(
                $"No entry in extensions/catalog.json has id '{extensionId}'; found "
                    + string.Join(", ", entries.Select(e => e.GetProperty("id").GetString())));
        }

        throw new InvalidOperationException(
            $"No extensions/catalog.json above {AppContext.BaseDirectory}, so the wire document path "
                + $"for '{extensionId}' cannot be resolved.");
    }
}
