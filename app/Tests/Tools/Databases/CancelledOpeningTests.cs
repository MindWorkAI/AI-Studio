using AIStudio.Settings;
using AIStudio.Tools.Databases;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Databases.ProvenanceStore;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Databases;

/// <summary>
/// Checks that a database nobody waits for anymore is not reported as broken.
/// </summary>
/// <remarks>
/// The databases open in the data directory, which is static state of the whole application, so these tests must not run
/// in parallel.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class CancelledOpeningTests
{
    private string testRoot = string.Empty;
    private string? previousDataDirectory;

    [SetUp]
    public void Prepare()
    {
        this.testRoot = Directory.CreateTempSubdirectory("cancelled-opening-").FullName;
        this.previousDataDirectory = SettingsManager.DataDirectory;
        SettingsManager.DataDirectory = this.testRoot;
    }

    [TearDown]
    public void CleanUp()
    {
        SettingsManager.DataDirectory = this.previousDataDirectory;

        // The pooled connections hold the files open, which would keep them from being deleted on Windows:
        SqliteConnection.ClearAllPools();
        Directory.Delete(this.testRoot, true);
    }

    [TestCase(DatabaseRole.INDEX_STORE)]
    [TestCase(DatabaseRole.PROVENANCE_STORE)]
    public async Task ACancelledOpeningIsNoFailure(DatabaseRole databaseRole)
    {
        var recorder = new LevelRecorder();

        var client = await OpenAsync(databaseRole, recorder, new CancellationToken(canceled: true));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(client.IsAvailable, Is.False);
            Assert.That(recorder.Levels, Is.EqualTo([LogLevel.Information]));
        }
    }

    [TestCase(DatabaseRole.INDEX_STORE)]
    [TestCase(DatabaseRole.PROVENANCE_STORE)]
    public async Task ADatabaseWhichCannotOpenIsAFailure(DatabaseRole databaseRole)
    {
        // A file where the folder of the databases belongs:
        await File.WriteAllTextAsync(Path.Combine(this.testRoot, "databases"), string.Empty);
        var recorder = new LevelRecorder();

        var client = await OpenAsync(databaseRole, recorder, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(client.IsAvailable, Is.False);
            Assert.That(recorder.Levels, Is.EqualTo([LogLevel.Warning]));
        }
    }

    private static Task<DatabaseClient> OpenAsync(DatabaseRole databaseRole, ILogger logger, CancellationToken token) => databaseRole is DatabaseRole.INDEX_STORE
        ? SqliteIndexStoreClientImplementation.CreateAsync(logger, NullLogger<DatabaseClient>.Instance, token)
        : SqliteProvenanceStoreClientImplementation.CreateAsync(logger, NullLogger<DatabaseClient>.Instance, token);

    /// <summary>
    /// Records how serious the messages are.
    /// </summary>
    private sealed class LevelRecorder : ILogger
    {
        public List<LogLevel> Levels { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => this.Levels.Add(logLevel);
    }
}