using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.FileSearch;
using AIStudio.Tools.Media;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Media;

/// <summary>
/// Checks where the Files tools find the transcript of a recording, and that nobody pays for one which exists.
/// </summary>
/// <remarks>
/// The tests set the data directory of the app while they run, so they must not run in parallel.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class FileTranscriptServiceTests
{
    private const string RECORDING = "Interview ä ß 日本.mp3";

    private const string DATA_SOURCE_ID = "5d3f4a30-6a41-4a0e-9d8f-0c6f1b7f2f11";

    private static readonly TranscriptionProvider PROVIDER = new() { Id = "test" };

    private string testRoot = string.Empty;
    private string folder = string.Empty;
    private string recordingPath = string.Empty;
    private string? previousDataDirectory;
    private SettingsManager settingsManager = null!;
    private PlayedTranscripts transcripts = null!;

    [SetUp]
    public async Task Prepare()
    {
        this.testRoot = Directory.CreateTempSubdirectory("ai-studio-file-transcript-service-").FullName;
        this.folder = Directory.CreateDirectory(Path.Combine(this.testRoot, "Aufnahmen")).FullName;
        this.recordingPath = Path.Combine(this.folder, RECORDING);
        await File.WriteAllTextAsync(this.recordingPath, "sound");

        this.previousDataDirectory = SettingsManager.DataDirectory;
        SettingsManager.DataDirectory = Directory.CreateDirectory(Path.Combine(this.testRoot, "data")).FullName;
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);
        this.transcripts = new PlayedTranscripts(this.settingsManager);
    }

    [TearDown]
    public void RestoreApplicationState()
    {
        SettingsManager.DataDirectory = this.previousDataDirectory;
        Directory.Delete(this.testRoot, true);
    }

    [Test]
    public async Task EveryTranscriptWhichExistsIsUsedInAFixedOrder()
    {
        this.AddDataSource();
        var inDataSource = await WriteAsync(await this.PathInDataSourceAsync(), "of the data source");
        var foundInDataSource = await this.FindAsync();
        var inStore = await WriteAsync(await this.PathInStoreAsync(), "of the Files tools");
        var foundInStore = await this.FindAsync();
        var beside = await WriteAsync(MediaSidecarTranscripts.GetFilePath(this.recordingPath), "next to the recording");
        var foundBeside = await this.FindAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(foundInDataSource.TranscriptPath, Is.EqualTo(inDataSource));
            Assert.That(foundInStore.TranscriptPath, Is.EqualTo(inStore));
            Assert.That(foundBeside.TranscriptPath, Is.EqualTo(beside));
            Assert.That(new[] { foundInDataSource.Status, foundInStore.Status, foundBeside.Status }, Is.All.EqualTo(PersistentMediaTranscriptStatus.READY));
            Assert.That(this.transcripts.TranscribedRecordings, Is.Empty);
        }
    }

    [Test]
    public async Task OnlyADataSourceWhichHoldsTheRecordingLendsItsTranscript()
    {
        this.AddDataSource(Directory.CreateDirectory(Path.Combine(this.testRoot, "Anderes")).FullName);
        await WriteAsync(await this.PathInDataSourceAsync(), "of the data source");

        Assert.That((await this.FindAsync()).Status, Is.EqualTo(PersistentMediaTranscriptStatus.NO_PROVIDER));
    }

    /// <summary>
    /// Checks that a transcript next to a recording passes the same check as every file the tools read.
    /// </summary>
    [Test]
    public async Task AnExcludedTranscriptNextToARecordingDoesNotCount()
    {
        await WriteAsync(MediaSidecarTranscripts.GetFilePath(this.recordingPath), "next to the recording");

        var found = await this.transcripts.FindAsync(this.Recording(), this.Roots(), ["*.transcript.md"], CancellationToken.None);

        Assert.That(found.Status, Is.EqualTo(PersistentMediaTranscriptStatus.NO_PROVIDER));
    }

    [Test]
    public async Task ATranscriptWhichALinkLeadsOutOfTheFolderDoesNotCount()
    {
        var outside = await WriteAsync(Path.Combine(this.testRoot, "geheim.md"), "outside");
        try
        {
            File.CreateSymbolicLink(MediaSidecarTranscripts.GetFilePath(this.recordingPath), outside);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            Assert.Ignore("Creating symbolic links needs a privilege this system does not grant.");
        }

        Assert.That((await this.FindAsync()).Status, Is.EqualTo(PersistentMediaTranscriptStatus.NO_PROVIDER));
    }

    [Test]
    public async Task AMissingTranscriptIsMadeOnceAndKeptBelowTheDataDirectory()
    {
        var first = await this.FindOrCreateAsync();
        var second = await this.FindOrCreateAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.Status, Is.EqualTo(PersistentMediaTranscriptStatus.READY));
            Assert.That(first.TranscriptPath, Is.EqualTo(await this.PathInStoreAsync()));
            Assert.That(await File.ReadAllTextAsync(first.TranscriptPath), Is.EqualTo("Guten Tag ä ß 日本."));
            Assert.That(second.Reused, Is.True);
            Assert.That(this.transcripts.TranscribedRecordings, Is.EqualTo(new[] { this.recordingPath }));
            Assert.That(Directory.GetFiles(this.folder), Has.Length.EqualTo(1), "The tools never write into the folders of the user.");
        }
    }

    [Test]
    public async Task WithoutAProviderNobodyTranscribes()
    {
        var result = await this.FindOrCreateAsync(provider: null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(PersistentMediaTranscriptStatus.NO_PROVIDER));
            Assert.That(this.transcripts.TranscribedRecordings, Is.Empty);
        }
    }

    /// <summary>
    /// Checks that using a transcript keeps it: UnusedFilesCleanupService goes by the time of the last use.
    /// </summary>
    [Test]
    public async Task UsingATranscriptKeepsItForAnotherWhile()
    {
        var path = await WriteAsync(await this.PathInStoreAsync(), "Transcript");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-FileTranscriptStore.UNUSED_DAYS + 1));

        await this.FindAsync();

        Assert.That(File.GetLastWriteTimeUtc(path), Is.EqualTo(DateTime.UtcNow).Within(TimeSpan.FromMinutes(5)));
    }

    [Test]
    public async Task TwoChatsWhichAskAtOncePayOnceAndBothSeeTheProgress()
    {
        var mayFinish = new TaskCompletionSource();
        this.transcripts.Transcription = async (reportProgress, token) =>
        {
            // Reports until both chats heard it, since the second one joins at some time later:
            while (!mayFinish.Task.IsCompleted)
            {
                reportProgress(MediaTranscriptionPhase.TRANSCODING, 0.5);
                await Task.Delay(10, token);
            }

            return MediaTranscriptionResult.Succeeded("Transcript");
        };

        var firstReported = new TaskCompletionSource<double?>();
        var secondReported = new TaskCompletionSource<double?>();
        var first = this.FindOrCreateAsync((_, share) => firstReported.TrySetResult(share));
        var second = this.FindOrCreateAsync((_, share) => secondReported.TrySetResult(share));
        var shares = await Task.WhenAll(firstReported.Task, secondReported.Task).WaitAsync(TimeSpan.FromSeconds(30));
        mayFinish.SetResult();
        var results = await Task.WhenAll(first, second);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(shares, Is.EqualTo(new double?[] { 0.5, 0.5 }));
            Assert.That(results.Select(result => result.Status), Is.All.EqualTo(PersistentMediaTranscriptStatus.READY));
            Assert.That(this.transcripts.TranscribedRecordings, Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task StoppingLeavesNothingHalfBehind()
    {
        var hasStarted = new TaskCompletionSource();
        var hasStopped = new TaskCompletionSource();
        this.transcripts.Transcription = async (_, token) =>
        {
            hasStarted.SetResult();
            try
            {
                await Task.Delay(Timeout.Infinite, token);
            }
            finally
            {
                hasStopped.SetResult();
            }

            return MediaTranscriptionResult.Succeeded("Transcript");
        };

        using var cancellation = new CancellationTokenSource();
        var transcription = this.FindOrCreateAsync(token: cancellation.Token);
        await hasStarted.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await cancellation.CancelAsync();
        var result = await transcription;
        await hasStopped.Task.WaitAsync(TimeSpan.FromSeconds(30));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(PersistentMediaTranscriptStatus.CANCELLED));
            Assert.That(File.Exists(await this.PathInStoreAsync()), Is.False);
        }
    }

    private IReadOnlyList<FileSearchRoot> Roots() => FileSearchRoots.Resolve(null, [], [this.folder], []).Roots;

    private FileSearchFile Recording() => new(this.Roots()[0], FileSearchRoots.DisplayPathOf(this.Roots()[0], this.recordingPath), this.recordingPath);

    private Task<PersistentMediaTranscriptResult> FindAsync() => this.transcripts.FindAsync(this.Recording(), this.Roots(), [], CancellationToken.None);

    private Task<PersistentMediaTranscriptResult> FindOrCreateAsync(Action<MediaTranscriptionPhase, double?>? reportProgress = null, CancellationToken token = default) => this.FindOrCreateAsync(PROVIDER, reportProgress, token);

    private Task<PersistentMediaTranscriptResult> FindOrCreateAsync(TranscriptionProvider? provider, Action<MediaTranscriptionPhase, double?>? reportProgress = null, CancellationToken token = default) =>
        this.transcripts.FindOrCreateAsync(this.Recording(), this.Roots(), [], provider, reportProgress ?? ((_, _) => { }), token);

    private void AddDataSource(string? path = null) => this.settingsManager.ConfigurationData.DataSources.Add(new DataSourceLocalDirectory
    {
        Id = DATA_SOURCE_ID,
        Name = "Aufnahmen",
        Type = DataSourceType.LOCAL_DIRECTORY,
        Path = path ?? this.folder,
        ConfidenceLevel = ConfidenceLevel.MEDIUM
    });

    private async Task<string> PathInStoreAsync() => (await new FileTranscriptStore(SettingsManager.DataDirectory!, new()).ResolveAsync(this.recordingPath, CancellationToken.None)).Path;

    private async Task<string> PathInDataSourceAsync() => (await DataSourceTranscriptStore.ForDataSource(DATA_SOURCE_ID).ResolveAsync(this.recordingPath, CancellationToken.None)).Path;

    private static async Task<string> WriteAsync(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, text);
        return path;
    }
}