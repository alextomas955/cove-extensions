using System.Globalization;
using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace WhisparrSync.Tests.TestSupport;

/// <summary>
/// Puts studios, performers, scenes and files into a host's library. Each member saves through a
/// context of its own, so a request reads what was stored and not what a tracker still holds.
/// </summary>
internal sealed class LibrarySeed(Func<DbContext> newContext)
{
    // Another spelling than the one this extension prefers. Cove reads the two as one source, so a
    // plain comparison shows here.
    public const string StashDb = "stashdb.org/graphql";

    private int _named;

    public Task<int> StudioAsync(string? remoteId = null, string endpoint = StashDb)
    {
        var name = Named("Studio");
        return SavedAsync(
            new Studio
            {
                Name = name,
                NameKey = name.ToLowerInvariant(),
                RemoteIds = remoteId is null ? [] : [new StudioRemoteId { Endpoint = endpoint, RemoteId = remoteId }],
            },
            studio => studio.Id);
    }

    public Task<int> PerformerAsync(string? remoteId = null, string endpoint = StashDb)
    {
        var name = Named("Performer");
        return SavedAsync(
            new Performer
            {
                Name = name,
                IdentityKey = name.ToLowerInvariant(),
                RemoteIds = remoteId is null ? [] : [new PerformerRemoteId { Endpoint = endpoint, RemoteId = remoteId }],
            },
            performer => performer.Id);
    }

    public Task<int> SceneAsync(
        string? remoteId = null, int? studioId = null, int? performerId = null, string endpoint = StashDb)
        => SavedAsync(
            new Video
            {
                Title = Named("Scene"),
                StudioId = studioId,
                RemoteIds = remoteId is null ? [] : [new VideoRemoteId { Endpoint = endpoint, RemoteId = remoteId }],
                VideoPerformers = performerId is { } id ? [new VideoPerformer { PerformerId = id }] : [],
            },
            video => video.Id);

    /// <summary>A scene as a scan leaves it, with no title or any other detail.</summary>
    public Task<int> UntitledSceneAsync(string? remoteId = null)
        => SavedAsync(
            new Video { RemoteIds = remoteId is null ? [] : [new VideoRemoteId { Endpoint = StashDb, RemoteId = remoteId }] },
            video => video.Id);

    public async Task ChangeAsync<T>(int id, Action<T> change)
        where T : class
    {
        await using var db = newContext();
        change((await db.FindAsync<T>([id], Ct))!);
        await db.SaveChangesAsync(Ct);
    }

    public async Task<int?> FileAtAsync(string path)
    {
        await using var db = newContext();
        return await db.Set<VideoFile>().Where(file => file.Path == path).Select(file => (int?)file.Id)
            .SingleOrDefaultAsync(Ct);
    }

    /// <summary>Records the file at <paramref name="path"/> and answers its row.</summary>
    /// <remarks>Cove computes the stored path from the folder on save, so no path is given it.</remarks>
    public async Task<int> FileAsync(string path, int? videoId = null, long size = 0)
    {
        var folderPath = path[..path.LastIndexOf('/')];
        await using var db = newContext();
        var folder = await db.Set<Folder>().FirstOrDefaultAsync(row => row.Path == folderPath, Ct)
            ?? new Folder { Path = folderPath };
        var file = new VideoFile
        {
            Basename = path[(path.LastIndexOf('/') + 1)..],
            ParentFolder = folder,
            VideoId = videoId,
            Size = size,
        };
        db.Add(file);
        await db.SaveChangesAsync(Ct);
        return file.Id;
    }

    /// <summary>Puts a file in the library with the hash Cove made of it.</summary>
    public async Task HashedFileAsync(
        int videoId, string type, string hash, double duration = 0, string path = "/hashed/file.mp4")
    {
        await using var db = newContext();
        var file = (await db.FindAsync<VideoFile>([await FileAsync(path, videoId)], Ct))!;
        file.Duration = duration;
        db.Add(new FileFingerprint { FileId = file.Id, Type = type, Value = hash });
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>Removes the row alone. The file on the disk stays.</summary>
    public async Task ForgetFileAsync(string path)
    {
        await using var db = newContext();
        Assert.Equal(1, await db.Set<VideoFile>().Where(file => file.Path == path).ExecuteDeleteAsync(Ct));
    }

    public Task<int> AddAsync(string kind, string? remoteId, string endpoint = StashDb)
        => kind switch
        {
            "studio" => StudioAsync(remoteId, endpoint),
            "performer" => PerformerAsync(remoteId, endpoint),
            _ => SceneAsync(remoteId, endpoint: endpoint),
        };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Named(string kind)
        => kind + " " + (++_named).ToString(CultureInfo.InvariantCulture);

    private async Task<int> SavedAsync<T>(T entity, Func<T, int> id)
        where T : class
    {
        await using var db = newContext();
        db.Add(entity);
        await db.SaveChangesAsync(Ct);
        return id(entity);
    }
}
