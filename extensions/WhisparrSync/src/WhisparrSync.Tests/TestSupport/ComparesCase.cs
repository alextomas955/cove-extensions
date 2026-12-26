using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace WhisparrSync.Tests.TestSupport;

/// <summary>Makes LIKE compare letter case, as Cove's own database does. SQLite does not on its own.</summary>
internal sealed class ComparesCase : DbConnectionInterceptor
{
    private const string Setting = "PRAGMA case_sensitive_like = ON";

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = connection.CreateCommand();
        command.CommandText = Setting;
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = Setting;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
