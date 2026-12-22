using AIStudio.Tools.Databases.IndexStore;

using Microsoft.EntityFrameworkCore;

namespace AIStudio.Tests.Tools.Databases;

/// <summary>
/// Checks that a lock which an earlier run left behind does not keep the databases from opening.
/// </summary>
[TestFixture]
public sealed class SqliteSchemaMigrationTests
{
    /// <summary>
    /// How long opening a database may take at most, far less than forever and far more than it needs.
    /// </summary>
    private static readonly TimeSpan PATIENCE = TimeSpan.FromSeconds(20);

    [Test]
    public async Task ALeftoverLockDoesNotHoldUpAnUpToDateProvenanceStore()
    {
        await using var store = await TemporaryProvenanceStore.CreateAsync();
        await using var context = store.CreateContext();
        await InsertLockAsync(context, DateTimeOffset.UtcNow);

        await store.MigrateAsync().WaitAsync(PATIENCE);

        Assert.That(await CountLocksAsync(context), Is.EqualTo(1), "Nothing is left to migrate, so nobody asks for the lock.");
    }

    [Test]
    public async Task ALeftoverLockDoesNotHoldUpAnUpToDateIndexStore()
    {
        await using var store = await TemporaryIndexStore.CreateAsync();
        await using var context = store.CreateContext();
        await InsertLockAsync(context, DateTimeOffset.UtcNow);

        await store.MigrateAsync().WaitAsync(PATIENCE);

        Assert.That(await CountLocksAsync(context), Is.EqualTo(1), "Nothing is left to migrate, so nobody asks for the lock.");
    }

    [Test]
    public async Task ANewDatabaseGetsItsSchemaAndKeepsNoLock()
    {
        await using var store = await TemporaryIndexStore.CreateAsync();
        await using var context = store.CreateContext();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await context.Database.GetPendingMigrationsAsync(), Is.Empty);
            Assert.That(await CountLocksAsync(context), Is.Zero);
        }
    }

    private static Task<int> InsertLockAsync(DbContext context, DateTimeOffset takenAt) =>
        context.Database.ExecuteSqlRawAsync("INSERT INTO \"__EFMigrationsLock\" (\"Id\", \"Timestamp\") VALUES (1, {0})", IndexStoreDateTimeOffset.ToUtcText(takenAt));

    private static Task<int> CountLocksAsync(DbContext context) =>
        context.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM \"__EFMigrationsLock\"").SingleAsync();
}