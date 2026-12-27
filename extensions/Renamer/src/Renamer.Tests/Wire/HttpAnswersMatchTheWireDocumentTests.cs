using System.Text;
using Cove.Core.Auth;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Wire;

// The document is made from the handlers' return types, so an answer written before a handler runs is not in
// it by itself.
public sealed class HttpAnswersMatchTheWireDocumentTests
{
    private static readonly string[] EveryPermission =
    [
        Permissions.VideosRead, Permissions.VideosWrite,
        Permissions.ImagesRead, Permissions.ImagesWrite,
        Permissions.AudiosRead, Permissions.AudiosWrite,
        Permissions.TextsRead, Permissions.TextsWrite,
        Permissions.ExtensionsConfigure,
    ];

    // The second caller is refused by the check in a handler. Cove's own check of a route is not mounted here.
    [Fact]
    public async Task EveryAnswerIsDeclaredForItsRoute()
    {
        var document = CommittedWireDocument.Read(ShippedExtension.Manifest.Id);
        var undeclared = new List<string>();

        foreach (var principal in new[]
                 {
                     FakePrincipalAccessor.WithPermissions(EveryPermission),
                     FakePrincipalAccessor.None(),
                 })
        {
            await using var host = await TransportHost.BootAsync(principal);
            Assert.NotEmpty(host.MountedRoutes);

            foreach ((string method, string pattern) in host.MountedRoutes)
            {
                foreach (var probe in ProbesFor(method))
                {
                    using var request = new HttpRequestMessage(
                        new HttpMethod(method), FillRouteValues(pattern))
                    {
                        Content = probe.Body is null
                            ? null
                            : new StringContent(probe.Body, Encoding.UTF8, probe.ContentType!),
                    };

                    using var response = await host.Client.SendAsync(request);
                    var complaint = await document.ExplainAsync(method, pattern, response);
                    if (complaint is not null)
                    {
                        undeclared.Add($"{method} {pattern} sent {probe.Name}: {complaint}");
                    }
                }
            }
        }

        Assert.Empty(undeclared);
    }

    private sealed record Probe(string Name, string? Body, string? ContentType);

    private static IEnumerable<Probe> ProbesFor(string method)
    {
        yield return new Probe("no body", null, null);
        if (method is not ("POST" or "PUT"))
        {
            yield break;
        }

        // Without a body the binding answers and the handler never runs.
        yield return new Probe(
            "a body every route binds",
            """{"entityType":"video","entityIds":[1]}""",
            "application/json");

        yield return new Probe("a body declared as text/plain", "{}", "text/plain");
        yield return new Probe("JSON that does not parse", "{", "application/json");
        yield return new Probe("JSON of the wrong shape", "[]", "application/json");
    }

    private static string FillRouteValues(string pattern)
        => string.Join('/', pattern.Split('/').Select(segment => segment.StartsWith('{') ? "1" : segment));
}
