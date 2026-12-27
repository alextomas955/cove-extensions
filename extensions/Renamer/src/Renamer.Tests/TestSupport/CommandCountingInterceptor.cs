using System.Collections.Concurrent;
using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Renamer.Tests.TestSupport;

// Counts commands, not rows. EF can split one query with includes into several commands.
public sealed class CommandCountingInterceptor : DbCommandInterceptor
{
    private int _readers;

    // Shared by the contexts of a parallel batch, so the count is atomic.
    public int ReaderCount
    {
        get => Volatile.Read(ref _readers);
        set => Volatile.Write(ref _readers, value);
    }

    public ConcurrentQueue<string> NonQueryTexts { get; } = new();

    // By the target of the delete, because the WHERE clause can name another table.
    public int DeletesAgainst(string table) => NonQueryTexts.Count(
        sql => Regex.IsMatch(
            sql, $"""DELETE\s+FROM\s+"?{Regex.Escape(table)}"?""",
            RegexOptions.IgnoreCase));

    public override ValueTask<DbDataReader> ReaderExecutedAsync(
        DbCommand command, CommandExecutedEventData eventData, DbDataReader result,
        CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _readers);
        return ValueTask.FromResult(result);
    }

    public override DbDataReader ReaderExecuted(
        DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
    {
        Interlocked.Increment(ref _readers);
        return result;
    }

    public override ValueTask<int> NonQueryExecutedAsync(
        DbCommand command, CommandExecutedEventData eventData, int result,
        CancellationToken cancellationToken = default)
    {
        NonQueryTexts.Enqueue(command.CommandText);
        return ValueTask.FromResult(result);
    }

    public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
    {
        NonQueryTexts.Enqueue(command.CommandText);
        return result;
    }
}
