using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace WhisparrSync.Tests.TestSupport;

/// <summary>The queries with a given text in them, among those sent to one host's database.</summary>
/// <remarks>Entity Framework tells the whole process of every query, so the others are left out.</remarks>
internal sealed class WatchedQueries : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
{
    private readonly string _database;
    private readonly string _text;
    private readonly List<IDisposable> _subscriptions = [];
    private Action? _beforeTheFirst;
    private readonly ConcurrentQueue<int> _asked = new();
    private int _open;

    public WatchedQueries(WhisparrSyncHost host, string text, Action? beforeTheFirst = null)
    {
        _beforeTheFirst = beforeTheFirst;
        using var db = host.NewContext();
        _database = db.Database.GetConnectionString()!;
        _text = text;
        _subscriptions.Add(DiagnosticListener.AllListeners.Subscribe(this));
    }

    /// <summary>How many parameters each query had, in the order they were sent.</summary>
    public IReadOnlyList<int> Asked => [.. _asked];

    /// <summary>How many of them have rows that are still being read.</summary>
    public int Open => Volatile.Read(ref _open);

    public void OnNext(DiagnosticListener value)
    {
        if (value.Name == DbLoggerCategory.Name)
        {
            _subscriptions.Add(value.Subscribe(this));
        }
    }

    public void OnNext(KeyValuePair<string, object?> value)
    {
        if (_beforeTheFirst is not null
            && value.Value is CommandEventData executing and not CommandEndEventData
            && value.Key == RelationalEventId.CommandExecuting.Name
            && IsWatched(executing.Context, executing.Command))
        {
            Interlocked.Exchange(ref _beforeTheFirst, null)?.Invoke();
        }
        else if (value.Value is CommandExecutedEventData executed && IsWatched(executed.Context, executed.Command))
        {
            _asked.Enqueue(executed.Command.Parameters.Count);
            Interlocked.Increment(ref _open);
        }
        else if (value.Value is DataReaderDisposingEventData ended && IsWatched(ended.Context, ended.Command))
        {
            Interlocked.Decrement(ref _open);
        }
    }

    public void OnCompleted()
    {
    }

    public void OnError(Exception error)
    {
    }

    public void Dispose() => _subscriptions.ForEach(subscription => subscription.Dispose());

    private bool IsWatched(DbContext? context, DbCommand command)
        => context?.Database.GetConnectionString() == _database
            && command.CommandText.Contains(_text, StringComparison.Ordinal);
}
