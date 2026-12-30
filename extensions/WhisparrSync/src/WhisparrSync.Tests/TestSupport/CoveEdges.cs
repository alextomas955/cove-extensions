using System.Collections.Concurrent;
using Cove.Core.Auth;
using Cove.Core.DTOs;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Microsoft.Extensions.Logging;

namespace WhisparrSync.Tests.TestSupport;

/// <summary>Cove's importer. It records the file as Cove does, and starts no scan.</summary>
/// <remarks>
/// A new scene gets no title. A scene with none that is given a file is named after that file. Cove
/// also announces each import to its extensions, and that is left to <see cref="Announcing"/>.
/// </remarks>
internal sealed class RecordingScanService(LibrarySeed library) : IScanService
{
    public List<ScanOperationOptions?> Started { get; } = [];

    public List<(string Path, int? VideoId)> Imported { get; } = [];

    /// <summary>What an import of a path raises, or null for one that is taken.</summary>
    public Func<string, Exception?> Refusing { get; set; } = _ => null;

    /// <summary>Awaited with the file's row before an import returns, where Cove announces it.</summary>
    public Func<int, Task> Announcing { get; set; } = _ => Task.CompletedTask;

    public string StartScan(ScanOperationOptions? options = null)
    {
        Started.Add(options);
        return "scan-" + Started.Count;
    }

    public async Task<int> ImportDownloadedVideoAsync(string path, int? videoId, CancellationToken ct = default)
    {
        Imported.Add((path, videoId));
        if (Refusing(path) is { } refusal)
        {
            throw refusal;
        }

        var held = videoId ?? await library.UntitledSceneAsync();
        if (videoId is not null)
        {
            await library.ChangeAsync<Video>(held, video => video.Title = string.IsNullOrWhiteSpace(video.Title)
                ? Path.GetFileNameWithoutExtension(path)
                : video.Title);
        }

        if (await library.FileAtAsync(path) is { } known)
        {
            await library.ChangeAsync<VideoFile>(known, file => file.VideoId = held);
            return held;
        }

        await Announcing(await library.FileAsync(path, held, new FileInfo(path).Length));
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
/// <remarks>As in Cove, the record is put on the scene it is handed and nothing is saved.</remarks>
internal sealed class RecordingMetadataServerService : IMetadataServerService
{
    public List<(int VideoId, string Endpoint, string RemoteId)> Merged { get; } = [];

    /// <summary>What the record does to the scene, and whether there was one.</summary>
    public Func<Video, Task<bool>> Merging { get; set; } = video =>
    {
        video.Title = "Title from the provider";
        return Task.FromResult(true);
    };

    public async Task<bool> MergeVideoAsync(
        Video video, string endpoint, string videoId, MetadataServerVideoImportRequestDto? importConfig,
        CancellationToken ct)
    {
        Merged.Add((video.Id, endpoint, videoId));
        var title = video.Title;
        var found = await Merging(video);

        // As in Cove, which overwrites a filled field where the request names no strategies.
        if (importConfig?.FieldStrategies is not null && !string.IsNullOrWhiteSpace(title))
        {
            video.Title = title;
        }

        return found;
    }
}

/// <summary>Cove's Research. It keeps what it was asked, and stores no result.</summary>
internal sealed class RecordingIdentifyService : IIdentifyService
{
    public List<(IdentifyOptionsDto? Options, PrincipalKind? As)> Started { get; } = [];

    public ICurrentPrincipalAccessor? Asking { get; set; }

    /// <summary>What a start raises, or null for one that is taken.</summary>
    public Exception? Refusing { get; set; }

    public string Start(IdentifyOptionsDto? options)
    {
        if (Refusing is { } refusal)
        {
            throw refusal;
        }

        Started.Add((options, Asking?.Current?.Kind));
        return "research-" + Started.Count;
    }
}

/// <summary>Every line this extension logged, which leaves out what Cove and the framework log.</summary>
/// <remarks>The client of Whisparr it carries counts as this extension, because nobody else brings it.</remarks>
internal sealed class CapturedLog : ILoggerProvider
{
    private readonly ConcurrentQueue<(LogLevel Level, string Message)> _lines = new();

    public IReadOnlyList<(LogLevel Level, string Message)> Lines => [.. _lines];

    public ILogger CreateLogger(string categoryName)
        => new Category(_lines, categoryName.StartsWith("Whisparr", StringComparison.Ordinal));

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
                // A sink writes an exception whole after the line that carries it.
                lines.Enqueue((logLevel, formatter(state, exception) + exception));
            }
        }
    }
}
