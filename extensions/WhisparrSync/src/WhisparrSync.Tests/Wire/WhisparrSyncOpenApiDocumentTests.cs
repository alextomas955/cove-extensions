using System.Text.Json;
using Cove.Core.Auth;
using Cove.Core.Interfaces;
using Cove.Plugins;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Wire;

// These cases read the committed wire document. The inherited case fails when that copy differs
// from what the shipped registrations produce, so an edit by hand cannot satisfy them.
public sealed class WhisparrSyncOpenApiDocumentTests : ExtensionOpenApiDocumentTests
{
    // Written out, because the registration declares it privately. A route with no tag of its own
    // gets one from the entry assembly, which is the test runner here.
    private const string WireTag = "WhisparrSync";

    protected override IApiExtension CreateExtension() => WhisparrSyncFixture.Create();

    // The shipped registrations, after what Cove registers itself. A route that takes a service neither
    // of them has fails to mount here, as it would in Cove. No service is resolved.
    protected override void ConfigureBindingServices(IServiceCollection services)
    {
        services.AddSingleton<ICurrentPrincipalAccessor>(_ => null!);
        services.AddSingleton<IJobService>(_ => null!);
        services.AddSingleton<IExtensionServiceScopeFactory>(_ => null!);
        CreateExtension().ConfigureServices(services, new ExtensionContext
        {
            Configuration = new ConfigurationBuilder().Build(),
            DataDirectory = string.Empty,
            CoveVersion = string.Empty,
        });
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

        // A document that described no property would otherwise pass by having nothing to check.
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

    [Fact]
    public void EveryOperationStatesTheWireTag()
    {
        using var document = CommittedDocument();
        var untagged = new List<string>();
        var operations = 0;

        foreach (var path in document.RootElement.GetProperty("paths").EnumerateObject())
        {
            foreach (var method in path.Value.EnumerateObject())
            {
                operations++;
                var stated = method.Value.TryGetProperty("tags", out var tags)
                    && tags.EnumerateArray().Any(tag => tag.GetString() == WireTag);

                if (!stated)
                {
                    untagged.Add($"{method.Name} {path.Name}");
                }
            }
        }

        Assert.NotEqual(0, operations);
        Assert.Empty(untagged);
    }

    // Takes the document, because a JsonElement cannot be read once the document it came from is
    // disposed.
    private static List<JsonProperty> Schemas(JsonDocument document)
        => document.RootElement
            .GetProperty("components")
            .GetProperty("schemas")
            .EnumerateObject()
            .ToList();

    private static JsonDocument CommittedDocument()
        => JsonDocument.Parse(File.ReadAllText(Path.Combine(ExtensionRoot(), "wire", "openapi.json")));

    // A lower-case letter, and nothing but letters and digits after it. A round trip through a
    // naming policy would agree with a name the policy mangles the same way.
    private static bool IsCamelCase(string name)
        => name.Length > 0 && char.IsLower(name[0]) && name.All(char.IsLetterOrDigit);

    // Found by the wire document, because the depth of the test assembly below the extension folder
    // varies.
    private static string ExtensionRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "wire", "openapi.json")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException(
            $"No wire/openapi.json above {AppContext.BaseDirectory}, so the committed wire document "
                + "cannot be read.");
    }
}
