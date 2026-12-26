using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WhisparrSync.Diagnostics;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

/// <summary>One performer this extension has read as visible in Whisparr, or made visible there.</summary>
/// <remarks>
/// A performer with a row that Whisparr now hides was hidden by a person: Whisparr hides one only
/// when it adds it. There is one row per performer, replaced when Whisparr's entry changes, and it is
/// only ever read by key.
/// </remarks>
internal sealed class ListedPerformerEntity
{
    /// <summary>The performer's identifier in the source Whisparr reads, in lowercase. The primary key.</summary>
    public string ForeignId { get; set; } = "";

    /// <summary>Which of Whisparr's entries was visible: a digest of the API key, then the entry's id.</summary>
    /// <remarks>
    /// An entry Whisparr made again after a delete has another id, and a new Whisparr has another key,
    /// so neither matches the old row. Whisparr's API leaves the entry's added date empty.
    /// </remarks>
    public string Entry { get; set; } = "";
}

/// <summary>The listed performers table's physical schema, as the host's migration applies it.</summary>
internal static class ListedPerformerSchema
{
    public const string TableName = "whisparrsync_listed_performers";

    /// <summary>The migration's name, which is frozen, as is its SQL.</summary>
    public const string Migration003Name = "003_create_whisparrsync_listed_performers";

    /// <remarks>
    /// Nothing here is provider-specific, because the same string runs on the database production
    /// uses and on the one the tests use.
    /// </remarks>
    public const string Migration003UpSql =
        """
        CREATE TABLE IF NOT EXISTS whisparrsync_listed_performers (
            foreign_id TEXT NOT NULL,
            entry      TEXT NOT NULL,
            PRIMARY KEY (foreign_id)
        );
        """;
}

/// <summary>Remembers which performers were visible, so one a person hides stays hidden.</summary>
internal sealed class ListedPerformerPort(DbContext db, ILogger<ListedPerformerPort> log)
{
    /// <summary>The entries of <paramref name="hidden"/> that were visible before.</summary>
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
            // The worker and a run can record one performer at the same time. The next read of these
            // performers finds them visible and records them again.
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

#pragma warning disable CA1308 // The stored spelling is the lowercase one Whisparr itself uses.
    private static string KeyOf(string foreignId) => foreignId.ToLowerInvariant();
#pragma warning restore CA1308

    private static string EntryOf(WhisparrBinding binding, WhisparrHeldCard card)
        => string.Create(
            CultureInfo.InvariantCulture,
            $"{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(binding.ApiKey)))}:{card.InstanceId}");
}
