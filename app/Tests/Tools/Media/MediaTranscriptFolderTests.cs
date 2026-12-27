using AIStudio.Tools;
using AIStudio.Tools.Media;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Media;

/// <summary>
/// Checks the folder which the data sources and the Files tools share for their transcripts.
/// </summary>
/// <remarks>
/// Each lets go of its transcripts by a rule of its own, so none may touch those of the others.
/// </remarks>
[TestFixture]
public sealed class MediaTranscriptFolderTests
{
    private static readonly string FIRST_KEY = new('d', 64);

    private static readonly string SECOND_KEY = new('e', 64);

    private static readonly string FILES_TOOLS_KEY = new('f', 64);

    private static readonly DateTime LAST_USED = new(2026, 12, 1, 8, 30, 0, DateTimeKind.Utc);

    private string rootPath = string.Empty;

    private DataSourceTranscriptStore firstDataSource = null!;

    private DataSourceTranscriptStore secondDataSource = null!;

    private string DataDirectory => Path.Combine(this.rootPath, "data");

    private string FilesToolsTranscript => new FileTranscriptStore(this.DataDirectory, new RecentFileHashes()).GetPath(FILES_TOOLS_KEY);

    [SetUp]
    public async Task WriteTranscriptsAsync()
    {
        this.rootPath = Path.Combine(Path.GetTempPath(), $"ai-studio-media-transcripts-{Guid.NewGuid():N}");
        this.firstDataSource = new(this.DataDirectory, Guid.NewGuid().ToString());
        this.secondDataSource = new(this.DataDirectory, Guid.NewGuid().ToString());
        foreach (var path in new[] { this.firstDataSource.GetPath(FIRST_KEY), this.secondDataSource.GetPath(SECOND_KEY), this.FilesToolsTranscript })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, "Transcript");
            File.SetLastWriteTimeUtc(path, LAST_USED);
        }
    }

    [TearDown]
    public void DeleteFolders()
    {
        if (Directory.Exists(this.rootPath))
            Directory.Delete(this.rootPath, true);
    }

    [Test]
    public async Task ABackupCopiesTheTranscriptsOfTheDataSourcesAndOfTheFilesTools()
    {
        await File.WriteAllTextAsync($"{this.firstDataSource.GetPath(FIRST_KEY)}.{Guid.NewGuid():N}.tmp", "Interrupted");
        await File.WriteAllTextAsync($"{this.FilesToolsTranscript}.{Guid.NewGuid():N}.tmp", "Interrupted");
        await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(this.FilesToolsTranscript)!, "notes.md"), "Not written by AI Studio");
        var otherFolder = Path.Combine(this.DataDirectory, MediaTranscriptFolder.NAME, "other");
        Directory.CreateDirectory(otherFolder);
        await File.WriteAllTextAsync(Path.Combine(otherFolder, $"{FIRST_KEY}.md"), "Not written by AI Studio");
        var copies = Path.Combine(this.rootPath, "copies");

        var copied = await MediaTranscriptFolder.CopyAllAsync(this.DataDirectory, copies, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(copied, Is.EqualTo(3));
            Assert.That(Directory.GetFiles(copies, "*", SearchOption.AllDirectories).Select(path => Path.GetRelativePath(copies, path)), Is.EquivalentTo(new[]
            {
                Path.GetRelativePath(this.DataDirectory, this.firstDataSource.GetPath(FIRST_KEY)),
                Path.GetRelativePath(this.DataDirectory, this.secondDataSource.GetPath(SECOND_KEY)),
                Path.GetRelativePath(this.DataDirectory, this.FilesToolsTranscript),
            }));
        }
    }

    /// <summary>
    /// Checks that a backup does not count as a use: the time of the last change tells when a transcript was used last.
    /// </summary>
    [Test]
    public async Task ACopyKeepsTheTimeOfTheLastUse()
    {
        var copies = Path.Combine(this.rootPath, "copies");

        await MediaTranscriptFolder.CopyAllAsync(this.DataDirectory, copies, CancellationToken.None);

        var copy = Path.Combine(copies, Path.GetRelativePath(this.DataDirectory, this.FilesToolsTranscript));
        Assert.That(File.GetLastWriteTimeUtc(copy), Is.EqualTo(LAST_USED).Within(TimeSpan.FromSeconds(2)));
    }

    [Test]
    public async Task ABackupWithoutTranscriptsCopiesNothing()
    {
        Assert.That(await MediaTranscriptFolder.CopyAllAsync(Path.Combine(this.rootPath, "empty"), Path.Combine(this.rootPath, "copies"), CancellationToken.None), Is.Zero);
    }

    [Test]
    public void CleaningUpAfterTheFilesToolsLeavesTheDataSourcesAlone()
    {
        var removed = UnusedFiles.Remove(FileTranscriptStore.DirectoryIn(this.DataDirectory), TimeSpan.FromDays(FileTranscriptStore.UNUSED_DAYS), LAST_USED.AddDays(FileTranscriptStore.UNUSED_DAYS + 1), NullLogger.Instance, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(removed, Is.EqualTo(1));
            Assert.That(File.Exists(this.FilesToolsTranscript), Is.False);
            Assert.That(File.Exists(this.firstDataSource.GetPath(FIRST_KEY)), Is.True, "It stays as long as its data source needs it.");
        }
    }

    [Test]
    public void DeletingADataSourceLeavesTheOtherTranscriptsAlone()
    {
        this.firstDataSource.DeleteAll();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(File.Exists(this.firstDataSource.GetPath(FIRST_KEY)), Is.False);
            Assert.That(File.Exists(this.secondDataSource.GetPath(SECOND_KEY)), Is.True);
            Assert.That(File.Exists(this.FilesToolsTranscript), Is.True);
        }
    }

    [Test]
    public void NoDataSourceTakesTheFolderOfTheFilesTools()
    {
        Assert.Throws<ArgumentException>(() => _ = new DataSourceTranscriptStore(this.DataDirectory, MediaTranscriptFolder.FILES_TOOLS));
    }
}