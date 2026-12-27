using System.Globalization;
using System.Text.Json;

namespace Cove.Extensions.Shared.Testing;

/// <summary>What an extension's committed wire document says each route answers.</summary>
/// <remarks>
/// The committed file and not a fresh emit. A fresh emit agrees with the registrations by construction,
/// and the TypeScript types are generated from the file.
/// </remarks>
public sealed class CommittedWireDocument
{
    private readonly JsonElement _paths;

    private CommittedWireDocument(JsonElement paths) => _paths = paths;

    public static CommittedWireDocument Read(string extensionId)
    {
        using var document = JsonDocument.Parse(
            File.ReadAllText(ExtensionOpenApiDocumentTests.CommittedDocumentPath(extensionId)));
        return new CommittedWireDocument(document.RootElement.GetProperty("paths").Clone());
    }

    /// <summary>
    /// Null where the document declares the status and the media type of <paramref name="answer"/> for
    /// the route, else what it is missing.
    /// </summary>
    public async Task<string?> ExplainAsync(string method, string pattern, HttpResponseMessage answer)
    {
        if (!_paths.TryGetProperty(pattern, out var path)
            || !path.TryGetProperty(method.ToLowerInvariant(), out var operation))
        {
            return "the document describes no such operation";
        }

        var status = ((int)answer.StatusCode).ToString(CultureInfo.InvariantCulture);
        if (!operation.GetProperty("responses").TryGetProperty(status, out var response))
        {
            return $"the server answered {status}, which the document does not declare";
        }

        if ((await answer.Content.ReadAsByteArrayAsync()).Length == 0)
        {
            return null;
        }

        var mediaType = answer.Content.Headers.ContentType?.MediaType;
        string[] declared = response.TryGetProperty("content", out var content)
            ? [.. content.EnumerateObject().Select(entry => entry.Name)]
            : [];
        if (declared.Contains(mediaType, StringComparer.Ordinal))
        {
            return null;
        }

        var alternatives = declared.Length == 0 ? "no body there" : string.Join(", ", declared);
        return $"the server answered {status} as {mediaType}, and the document declares {alternatives}";
    }
}
