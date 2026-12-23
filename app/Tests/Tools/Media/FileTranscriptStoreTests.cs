using AIStudio.Settings;
using AIStudio.Tools;
using AIStudio.Tools.Media;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Media;

/// <summary>
/// Checks where the Files tools keep the transcripts of recordings.
/// </summary>
[TestFixture]
public sealed class FileTranscriptStoreTests
{
    private string rootPath = string.Empty;

    private string dataDirectory = string.Empty;

    private string userFolder = string.Empty;

    [SetUp]
    public void CreateFolders()
    {
        this.rootPath = Path.Combine(Path.GetTempPath(), $"ai-studio-file-transcripts-{Guid.NewGuid():N}");
        this.dataDirectory = Path.Combine(this.rootPath, "data");
        this.userFolder = Path.Combine(this.rootPath, "user");
        Directory.CreateDirectory(this.dataDirectory);
        Directory.CreateDirectory(this.userFolder);
    }

    [TearDown]
    public void DeleteFolders()
    {
        if (Directory.Exists(this.rootPath))
            Directory.Delete(this.rootPath, true);
    }

    [Test]
    public async Task ATranscriptIsNamedAfterTheContentOfItsRecording()
    {
        var recording = await this.WriteRecordingAsync("Interview ä 日本.mp3", "abc");
        var copy = await this.WriteRecordingAsync("Kopie.mp4", "abc");
        var store = this.Store();

        var slot = await store.ResolveAsync(recording, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(slot.Path, Is.EqualTo(Path.Join(this.dataDirectory, "mediaTranscripts", "files", "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad.md")));
            Assert.That(await store.ResolveAsync(copy, CancellationToken.None), Is.EqualTo(slot));
        }
    }

    [Test]
    public async Task ARecordingIsPaidForOnlyOnceAndItsFolderStaysUntouched()
    {
        var recording = await this.WriteRecordingAsync("recording.mp3", "abc");
        var calls = 0;

        var first = await TranscribeAsync(recording);
        var moved = Path.Combine(this.userFolder, "moved.mp3");
        File.Move(recording, moved);
        var second = await TranscribeAsync(moved);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.Status, Is.EqualTo(PersistentMediaTranscriptStatus.READY));
            Assert.That(second.Reused, Is.True);
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(await File.ReadAllTextAsync(second.TranscriptPath), Is.EqualTo("Transcript"));
            Assert.That(Directory.GetFiles(this.userFolder), Has.Length.EqualTo(1));
        }

        return;

        Task<PersistentMediaTranscriptResult> TranscribeAsync(string path) => PersistentMediaTranscript.ReadOrCreateAsync(this.Store(), path, new TranscriptionProvider { Id = "test" }, (_, _, _) =>
        {
            calls++;
            return Task.FromResult(MediaTranscriptionResult.Succeeded("Transcript"));
        }, NullLogger.Instance, CancellationToken.None);
    }

    [TestCase("")]
    [TestCase("../../settings")]
    [TestCase("BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD")]
    public void AKeyWhichIsNoHashNamesNoFile(string key) => Assert.Throws<ArgumentException>(() => this.Store().GetPath(key));

    private FileTranscriptStore Store() => new(this.dataDirectory, new RecentFileHashes());

    private async Task<string> WriteRecordingAsync(string name, string content)
    {
        var path = Path.Combine(this.userFolder, name);
        await File.WriteAllTextAsync(path, content);
        return path;
    }
}