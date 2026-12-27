using System.Diagnostics;

using AIStudio.Tools.Databases.IndexStore;

using Microsoft.EntityFrameworkCore;

namespace AIStudio.Tools.Databases;

/// <summary>
/// Brings the schema of a SQLite database up to date.
/// </summary>
/// <remarks>
/// EF Core guards every migration with a row in the table __EFMigrationsLock, also when nothing is
/// left to migrate, and waits for that row to go without any limit. A process which ends meanwhile
/// leaves the row behind, and the runtime ends the .NET server by killing it. So the lock is only
/// taken when there is something to migrate, and a lock of an earlier run is removed before.
/// </remarks>
internal static class SqliteSchemaMigration
{
    /// <summary>
    /// How long a lock which may still be in use is waited for.
    /// </summary>
    private static readonly TimeSpan LOCK_PATIENCE = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan LOCK_CHECK_INTERVAL = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// When this process started. Nobody holds a lock from before anymore: AI Studio runs only once at
    /// a time, and its runtime ends a server left over from an earlier run before it starts a new one.
    /// </summary>
    /// <remarks>
    /// In the development environment, the developer starts the server, and the runtime ends none.
    /// There, end the old server before starting a new one, above all while it migrates a database.
    /// </remarks>
    private static readonly DateTimeOffset PROCESS_STARTED_AT = GetProcessStart();

    /// <summary>
    /// Applies the migrations a database still lacks.
    /// </summary>
    /// <remarks>
    /// A migration which began is neither cancelled nor limited in time: a large index may take a
    /// while, and EF Core may keep its lock when it is cancelled right after it took it. The same may
    /// happen when it fails there. Such a lock is from this very process, so every further attempt
    /// gives up on it, and only the next start removes it.
    /// </remarks>
    /// <param name="context">The context of the database.</param>
    /// <param name="logger">Notes a lock which was removed.</param>
    /// <param name="token">The cancellation token, which counts until the migration begins.</param>
    /// <param name="lockPatience">How long to wait for a lock which may still be in use; null for the usual time.</param>
    /// <exception cref="TimeoutException">Another process kept its lock for too long.</exception>
    public static async Task MigrateAsync(DbContext context, ILogger logger, CancellationToken token, TimeSpan? lockPatience = null)
    {
        var pendingMigrations = await context.Database.GetPendingMigrationsAsync(token);
        if (pendingMigrations.Any())
        {
            await WaitUntilUnlockedAsync(context, logger, lockPatience ?? LOCK_PATIENCE, token);
            token.ThrowIfCancellationRequested();
            await context.Database.MigrateAsync(CancellationToken.None);
        }

        await context.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", token);
    }

    /// <summary>
    /// Removes the lock of an earlier run, and waits for one which may still be in use.
    /// </summary>
    private static async Task WaitUntilUnlockedAsync(DbContext context, ILogger logger, TimeSpan patience, CancellationToken token)
    {
        var waiting = Stopwatch.StartNew();
        while (await ReadLockTimestampAsync(context, token) is { } timestamp)
        {
            //
            // A lock from the future is from an earlier run as well: the clock was set back since. A time
            // nobody can read counts as 1970, so its lock goes, too. This process writes only readable ones.
            //
            var takenAt = IndexStoreDateTimeOffset.ParseUtc(timestamp);
            if (takenAt < PROCESS_STARTED_AT || takenAt > DateTimeOffset.UtcNow)
            {
                // Only the lock which was read, never one somebody took since:
                await context.Database.ExecuteSqlRawAsync("DELETE FROM \"__EFMigrationsLock\" WHERE \"Timestamp\" = {0}", [timestamp], token);
                logger.LogWarning("Removed an abandoned migration lock from {LockTimestamp} from the database '{DatabasePath}'. An earlier run ended before it released the lock.", timestamp, context.Database.GetDbConnection().DataSource);
                continue;
            }

            if (waiting.Elapsed >= patience)
                throw new TimeoutException($"The database is locked for a migration since {timestamp}.");

            await Task.Delay(LOCK_CHECK_INTERVAL, token);
        }
    }

    /// <summary>
    /// Reads when the migration lock of a database was taken.
    /// </summary>
    /// <returns>The time as EF Core wrote it, or null when nobody holds the lock.</returns>
    private static async Task<string?> ReadLockTimestampAsync(DbContext context, CancellationToken token)
    {
        // Opened through the context, so that its interceptors see the connection:
        await context.Database.OpenConnectionAsync(token);
        try
        {
            await using var command = context.Database.GetDbConnection().CreateCommand();

            // A database which was never migrated has no such table yet:
            command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = '__EFMigrationsLock'";
            if (await command.ExecuteScalarAsync(token) is not > 0L)
                return null;

            command.CommandText = "SELECT \"Timestamp\" FROM \"__EFMigrationsLock\" LIMIT 1";
            return (await command.ExecuteScalarAsync(token))?.ToString();
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }

    private static DateTimeOffset GetProcessStart()
    {
        using var process = Process.GetCurrentProcess();
        return process.StartTime;
    }
}