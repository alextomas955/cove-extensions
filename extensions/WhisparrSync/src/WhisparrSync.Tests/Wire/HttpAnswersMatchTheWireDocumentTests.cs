using System.Text;
using Cove.Core.Auth;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Wire;

// The document is emitted from what the handlers return. What is written in front of a handler, such as
// a body that does not bind, is invisible to that emit, so the answers are compared over real HTTP.
public sealed class HttpAnswersMatchTheWireDocumentTests
{
    // Whisparr calls the other tier, the callback, and reads no more than its status.
    private static readonly IReadOnlyList<RouteCase> ReadersRoutes =
        [.. MountedRoutes.Cases.Where(route => route.Tier != RouteTier.Secret)];

    // An empty library with no connection makes the routes refuse, and a finished setup makes them answer.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EveryAnswerIsDeclaredForItsRoute(bool setUp)
    {
        await using var host = setUp
            ? await ExampleLibrary.StartAsync(held: true)
            : await WhisparrSyncHost.StartAsync(connected: false);
        var document = CommittedWireDocument.Read(host.Extension.Id);
        var undeclared = new List<string>();

        foreach (var caller in new CovePrincipal?[] { WhisparrSyncHost.CallerHolding("*"), null })
        {
            foreach (var route in ReadersRoutes)
            {
                foreach (var kind in route.Kinds)
                {
                    foreach (var (sent, body) in BodiesFor(route))
                    {
                        host.Caller = caller;
                        using var request = route.Request(host, kind);
                        request.Content = body ?? request.Content;
                        using var answer = await host.Http.SendAsync(request, TestContext.Current.CancellationToken);
                        if (await document.ExplainAsync(route.Method, host.Route(route.Route), answer) is { } missing)
                        {
                            undeclared.Add($"{route} for a {kind}, sent {sent}: {missing}");
                        }
                    }
                }
            }
        }

        Assert.True(undeclared.Count == 0, string.Join(Environment.NewLine, undeclared));
    }

    // Null leaves the body the case has.
    private static IEnumerable<(string Sent, HttpContent? Body)> BodiesFor(RouteCase route)
    {
        yield return ("its own body", null);
        if (route.Method == "GET")
        {
            yield break;
        }

        yield return ("a body declared as text/plain", new StringContent("{}", Encoding.UTF8, "text/plain"));
        yield return ("JSON that does not parse", new StringContent("{", Encoding.UTF8, "application/json"));
        yield return ("JSON of the wrong shape", new StringContent("[]", Encoding.UTF8, "application/json"));
    }
}
