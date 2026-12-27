using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;

namespace WhisparrSync.Identity;

internal sealed record EntityName(string Name, IReadOnlyList<string> Aliases);

internal sealed class EntityNamePort(DbContext db)
{
    /// <summary>Null where the library holds no such entity.</summary>
    public async Task<EntityName?> ReadNameAsync(
        WhisparrEntityKind kind, int coveId, CancellationToken ct)
        => kind switch
        {
            WhisparrEntityKind.Studio => await db.Set<Studio>()
                .AsNoTracking()
                .Where(row => row.Id == coveId)
                .Select(row => new EntityName(
                    row.Name, row.Aliases.Select(alias => alias.Alias).ToList()))
                .FirstOrDefaultAsync(ct)
                .ConfigureAwait(false),
            WhisparrEntityKind.Performer => await db.Set<Performer>()
                .AsNoTracking()
                .Where(row => row.Id == coveId)
                .Select(row => new EntityName(
                    row.Name, row.Aliases.Select(alias => alias.Alias).ToList()))
                .FirstOrDefaultAsync(ct)
                .ConfigureAwait(false),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

    /// <summary>Null where the library holds no title for the scene, or no such scene.</summary>
    public Task<string?> ReadSceneTitleAsync(int coveId, CancellationToken ct)
        => db.Set<Video>()
            .AsNoTracking()
            .Where(video => video.Id == coveId)
            .Select(video => video.Title)
            .FirstOrDefaultAsync(ct);
}
