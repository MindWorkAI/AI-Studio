using Microsoft.EntityFrameworkCore;

namespace AIStudio.Tools.Databases;

/// <summary>
/// Brings the schema of a SQLite database up to date.
/// </summary>
/// <remarks>
/// EF Core guards every migration with a row in the table __EFMigrationsLock, also when nothing is
/// left to migrate, and waits for that row to go without any limit. A process which ends meanwhile
/// leaves the row behind, and the runtime ends the .NET server by killing it. So the lock is only
/// taken when there is something to migrate.
/// </remarks>
internal static class SqliteSchemaMigration
{
    /// <summary>
    /// Applies the migrations a database still lacks.
    /// </summary>
    /// <remarks>
    /// A migration which began is not cancelled: EF Core may keep its lock when it is cancelled
    /// right after it took it, and would then wait for its own lock the next time.
    /// </remarks>
    /// <param name="context">The context of the database.</param>
    /// <param name="token">The cancellation token, which counts until the migration begins.</param>
    public static async Task MigrateAsync(DbContext context, CancellationToken token)
    {
        var pendingMigrations = await context.Database.GetPendingMigrationsAsync(token);
        if (pendingMigrations.Any())
        {
            token.ThrowIfCancellationRequested();
            await context.Database.MigrateAsync(CancellationToken.None);
        }

        await context.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", token);
    }
}