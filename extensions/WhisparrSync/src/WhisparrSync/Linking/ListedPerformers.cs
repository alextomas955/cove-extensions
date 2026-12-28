using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WhisparrSync.Diagnostics;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Linking;

/// <summary>
/// One performer this extension has read as visible in Whisparr, or made visible there. Whisparr
/// hides a performer only when it adds it, so one with a row that is hidden now was hidden by the
/// user.
/// </summary>
internal sealed class ListedPerformerEntity
{
    /// <summary>In the source Whisparr reads, in lowercase. The primary key.</summary>
    public string ForeignId { get; set; } = "";

    /// <summary>
    /// A digest of the API key, then the id of Whisparr's entry. An entry made again after a delete
    /// has another id, and a new Whisparr has another key, so neither matches the old row.
    /// Whisparr's API leaves the entry's added date empty.
    /// </summary>
    public string Entry { get; set; } = "";
}

internal static class ListedPerformerSchema
{
    public const string TableName = "whisparrsync_listed_performers";

    /// <summary>
    /// Cove records a migration by name and skips a name it has applied. A schema change is a new
    /// migration with a new name.
    /// </summary>
    public const string Migration003Name = "003_create_whisparrsync_listed_performers";

    /// <summary>The same string runs on Postgres and on the database the tests use.</summary>
    public const string Migration003UpSql =
        """
        CREATE TABLE IF NOT EXISTS whisparrsync_listed_performers (
            foreign_id TEXT NOT NULL,
            entry      TEXT NOT NULL,
            PRIMARY KEY (foreign_id)
        );
        """;
}

/// <summary>Remembers which performers were visible, so one the user hides stays hidden.</summary>
internal sealed class ListedPerformerPort(DbContext db, ILogger<ListedPerformerPort> log)
{
    public async Task<IReadOnlySet<string>> SeenVisibleAsync(
        WhisparrBinding binding,
        IReadOnlyDictionary<string, WhisparrHeldCard> hidden,
        CancellationToken ct)
    {
        var stored = await StoredAsync(hidden.Keys, ct).ConfigureAwait(false);
        return hidden
            .Where(entry => stored.TryGetValue(KeyOf(entry.Key), out var row)
                && row.Entry == EntryOf(binding, entry.Value))
            .Select(entry => entry.Key)
            .ToHashSet(StringComparer.Ordinal);
    }

    public async Task RecordAsync(
        WhisparrBinding binding,
        IReadOnlyCollection<KeyValuePair<string, WhisparrHeldCard>> visible,
        CancellationToken ct)
    {
        if (visible.Count == 0)
        {
            return;
        }

        var stored = await StoredAsync(visible.Select(entry => entry.Key), ct).ConfigureAwait(false);
        foreach (var (foreignId, card) in visible)
        {
            if (stored.TryGetValue(KeyOf(foreignId), out var row))
            {
                row.Entry = EntryOf(binding, card);
            }
            else
            {
                db.Set<ListedPerformerEntity>().Add(
                    new ListedPerformerEntity
                    {
                        ForeignId = KeyOf(foreignId),
                        Entry = EntryOf(binding, card),
                    });
            }
        }

        try
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateException failure)
        {
            // The worker and a run can record one performer at the same time. The next read finds
            // it visible and records it again.
            var classified = WhisparrSyncLog.Classify(failure);
            WhisparrSyncLog.ListedPerformersNotRecorded(log, classified);
            db.ChangeTracker.Clear();
        }
    }

    private async Task<Dictionary<string, ListedPerformerEntity>> StoredAsync(
        IEnumerable<string> foreignIds, CancellationToken ct)
    {
        string[] keys = [.. foreignIds.Select(KeyOf)];
        return await db.Set<ListedPerformerEntity>()
            .Where(row => keys.Contains(row.ForeignId))
            .ToDictionaryAsync(row => row.ForeignId, StringComparer.Ordinal, ct)
            .ConfigureAwait(false);
    }

    private static string KeyOf(string foreignId) => foreignId.ToLowerInvariant();

    private static string EntryOf(WhisparrBinding binding, WhisparrHeldCard card)
        => string.Create(
            CultureInfo.InvariantCulture,
            $"{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(binding.ApiKey)))}:{card.InstanceId}");
}
