using System.Collections.Concurrent;
using Cove.Core.DTOs;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Microsoft.Extensions.Logging;

namespace WhisparrSync.Tests.TestSupport;

/// <summary>Cove's importer. It records the file as Cove does, and starts no scan.</summary>
internal sealed class RecordingScanService(LibrarySeed library) : IScanService
{
    public List<ScanOperationOptions?> Started { get; } = [];

    public List<(string Path, int? VideoId)> Imported { get; } = [];

    public string StartScan(ScanOperationOptions? options = null)
    {
        Started.Add(options);
        return "scan-" + Started.Count;
    }

    public async Task<int> ImportDownloadedVideoAsync(string path, int? videoId, CancellationToken ct = default)
    {
        Imported.Add((path, videoId));
        var held = videoId ?? await library.SceneAsync();
        await library.FileAsync(path, held, new FileInfo(path).Length);
        return held;
    }

    public Task<int> ImportDownloadedImageAsync(string path, int? imageId, CancellationToken ct = default)
        => throw new NotSupportedException();

    public Task<int> ImportDownloadedGalleryAsync(string path, int? galleryId, CancellationToken ct = default)
        => throw new NotSupportedException();

    public Task<int> ImportDownloadedAudioAsync(string path, int? audioId, CancellationToken ct = default)
        => throw new NotSupportedException();

    public Task<int> ImportDownloadedTextAsync(string path, int? textDocumentId, CancellationToken ct = default)
        => throw new NotSupportedException();
}

/// <summary>Cove's own reading of a metadata server, which finds a record for every scene.</summary>
internal sealed class RecordingMetadataServerService : IMetadataServerService
{
    public List<(int VideoId, string Endpoint, string RemoteId)> Merged { get; } = [];

    public Task<bool> MergeVideoAsync(
        Video video, string endpoint, string videoId, MetadataServerVideoImportRequestDto? importConfig,
        CancellationToken ct)
    {
        Merged.Add((video.Id, endpoint, videoId));
        return Task.FromResult(true);
    }
}

/// <summary>Every line this extension logged, which leaves out what Cove and the framework log.</summary>
internal sealed class CapturedLog : ILoggerProvider
{
    private readonly ConcurrentQueue<(LogLevel Level, string Message)> _lines = new();

    public IReadOnlyList<(LogLevel Level, string Message)> Lines => [.. _lines];

    public ILogger CreateLogger(string categoryName)
        => new Category(_lines, categoryName.StartsWith("WhisparrSync", StringComparison.Ordinal));

    public void Dispose()
    {
    }

    private sealed class Category(ConcurrentQueue<(LogLevel, string)> lines, bool kept) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel) => kept;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (kept)
            {
                lines.Enqueue((logLevel, formatter(state, exception)));
            }
        }
    }
}
