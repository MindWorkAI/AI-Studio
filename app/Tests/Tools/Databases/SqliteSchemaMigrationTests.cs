using System.Globalization;

using AIStudio.Tools.Databases;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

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

    /// <summary>
    /// The schema of an index which still lacks migrations.
    /// </summary>
    private const string EARLIER_SCHEMA = "20261018000000_MediaTranscriptKey";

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

    [TestCase(-7, Description = "Taken before this process started.")]
    [TestCase(7, Description = "Taken before the clock was set back.")]
    public async Task ALockOfAnEarlierRunIsRemovedBeforeAMigration(int daysFromNow)
    {
        await using var store = await TemporaryIndexStore.CreateAsync(EARLIER_SCHEMA);
        await using var context = store.CreateContext();
        await InsertLockAsync(context, DateTimeOffset.UtcNow.AddDays(daysFromNow));

        await store.MigrateAsync().WaitAsync(PATIENCE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await context.Database.GetPendingMigrationsAsync(), Is.Empty);
            Assert.That(await CountLocksAsync(context), Is.Zero);
        }
    }

    [Test]
    public async Task ALockWhichMayBeInUseIsKeptAndGivenUpOn()
    {
        await using var store = await TemporaryIndexStore.CreateAsync(EARLIER_SCHEMA);
        await using var context = store.CreateContext();
        await InsertLockAsync(context, DateTimeOffset.UtcNow);

        // NUnit runs the migration right here, before the test leaves the scope of the context:
        // ReSharper disable once AccessToDisposedClosure
        Assert.That(async () => await SqliteSchemaMigration.MigrateAsync(context, NullLogger.Instance, CancellationToken.None, TimeSpan.FromMilliseconds(300)).WaitAsync(PATIENCE), Throws.TypeOf<TimeoutException>().With.Message.Contains("locked"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await context.Database.GetPendingMigrationsAsync(), Is.Not.Empty, "Another process may be migrating, so nothing was changed.");
            Assert.That(await CountLocksAsync(context), Is.EqualTo(1));
        }
    }

    [Test]
    public async Task ALockReleasedInTimeLetsTheMigrationRun()
    {
        await using var store = await TemporaryIndexStore.CreateAsync(EARLIER_SCHEMA);
        await using var context = store.CreateContext();
        await InsertLockAsync(context, DateTimeOffset.UtcNow);

        var migration = store.MigrateAsync();
        Assert.That(migration.IsCompleted, Is.False, "The lock is still held.");
        await context.Database.ExecuteSqlRawAsync("DELETE FROM \"__EFMigrationsLock\"");
        await migration.WaitAsync(PATIENCE);

        Assert.That(await context.Database.GetPendingMigrationsAsync(), Is.Empty);
    }

    /// <summary>
    /// Leaves a lock behind the way EF Core writes it, its format of the time included.
    /// </summary>
    private static Task<int> InsertLockAsync(DbContext context, DateTimeOffset takenAt) =>
        context.Database.ExecuteSqlRawAsync("INSERT INTO \"__EFMigrationsLock\" (\"Id\", \"Timestamp\") VALUES (1, {0})", takenAt.ToString(@"yyyy\-MM\-dd HH\:mm\:ss.FFFFFFFzzz", CultureInfo.InvariantCulture));

    private static Task<int> CountLocksAsync(DbContext context) =>
        context.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM \"__EFMigrationsLock\"").SingleAsync();
}