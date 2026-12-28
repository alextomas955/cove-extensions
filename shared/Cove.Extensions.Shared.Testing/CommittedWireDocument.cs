using System.Globalization;
using System.Text.Json;

namespace Cove.Extensions.Shared.Testing;

/// <summary>What an extension's committed wire document says each route answers.</summary>
/// <remarks>Reads the committed file, because the TypeScript types are generated from it.</remarks>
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

    /// <summary>What the document lacks for <paramref name="answer"/>, or null when it describes it.</summary>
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
