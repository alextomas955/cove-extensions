using System.Text.Json.Nodes;
using System.Web;

namespace WhisparrSync.Tests.TestSupport;

/// <summary>One request that left the product, as it was sent.</summary>
/// <remarks>ApiKey is what the request proves itself with, in the header its host reads it from.</remarks>
internal sealed record SentRequest(HttpMethod Method, Uri Address, string? Body, string? ApiKey)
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
