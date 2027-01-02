using System.Text.Json.Nodes;
using System.Web;

namespace WhisparrSync.Tests.TestSupport;

/// <summary>One request that left the extension, as it was sent.</summary>
internal sealed record SentRequest(HttpMethod Method, Uri Address, string? Body, string? ApiKey, string UserAgent)
{
    /// <summary>The path below Whisparr's API prefix, or the whole path for any other address.</summary>
    public string Route { get; } = Below(Uri.UnescapeDataString(Address.AbsolutePath));

    public JsonNode? Json => string.IsNullOrEmpty(Body) ? null : JsonNode.Parse(Body);

    public bool Is(HttpMethod method, string route) => Method == method && Route == route;

    public string? Query(string name) => HttpUtility.ParseQueryString(Address.Query)[name];

    public override string ToString() => $"{Method} {Route}";

    private static string Below(string path)
        => path.StartsWith(WhisparrDouble.ApiPrefix, StringComparison.Ordinal)
            ? path[WhisparrDouble.ApiPrefix.Length..]
            : path;
}
