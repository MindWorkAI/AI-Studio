using AIStudio.Tools;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks which vanished files of a folder data source count as renamed, so they keep their embeddings.
/// </summary>
[TestFixture]
public sealed class RenamedFilesTests
{
    private const string DATA_SOURCE_ID = "5d4c3b2a-1f0e-4d9c-8b7a-6f5e4d3c2b1a";

    private static readonly DateTime WRITTEN_UTC = new(2026, 12, 19, 17, 30, 0, DateTimeKind.Utc);

    private string testRoot = string.Empty;

    [SetUp]
    public void CreateTestRoot()
    {
        this.testRoot = Path.Combine(Path.GetTempPath(), $"ai-studio-renamed-files-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this.testRoot);
    }

    [TearDown]
    public void DeleteTestRoot() => Directory.Delete(this.testRoot, true);

    [Test]
    public void AFileWithTheSizeTimeAndExtensionOfAVanishedOneIsThatFile()
    {
        var manifest = new DataSourceEmbeddingManifest();
        var oldPath = this.Store(manifest, "Atlas.pdf", 1024, WRITTEN_UTC);
        var renamed = this.CreateFile(Path.Combine("Lexikon", "Atlas der Welt.PDF"), 1024, WRITTEN_UTC);

        var candidates = RenamedFiles.FindCandidates(manifest, [oldPath], [renamed]);
        var renamedFiles = RenamedFiles.Pair(manifest, candidates.Single(), new Dictionary<string, string>());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(candidates.Single().ComparesContent, Is.False, "The index kept no hash of this file.");
            Assert.That(renamedFiles.Single().OldPath, Is.EqualTo(oldPath));
            Assert.That(renamedFiles.Single().File.FullName, Is.EqualTo(renamed.FullName), "Moving to another folder and changing the case of the extension keep a file what it is.");
            Assert.That(renamedFiles.Single().Record, Is.SameAs(manifest.Files[oldPath]));
        }
    }

    [TestCase("size")]
    [TestCase("time")]
    [TestCase("extension")]
    public void AFileWhichDiffersInSizeTimeOrExtensionIsAnotherFile(string difference)
    {
        var manifest = new DataSourceEmbeddingManifest();
        var oldPath = this.Store(manifest, "notes.md", 1024, WRITTEN_UTC);
        var other = difference switch
        {
            "size" => this.CreateFile("notes, edited.md", 1025, WRITTEN_UTC),
            "time" => this.CreateFile("notes, edited.md", 1024, WRITTEN_UTC.AddSeconds(1)),
            _ => this.CreateFile("notes.txt", 1024, WRITTEN_UTC),
        };

        Assert.That(RenamedFiles.FindCandidates(manifest, [oldPath], [other]), Is.Empty);
    }

    [Test]
    public void FilesWhichLookAlikeStayUnpairedWithoutTheHashesOfTheirContents()
    {
        var manifest = new DataSourceEmbeddingManifest();
        string[] oldPaths = [this.Store(manifest, "a.md", 1024, WRITTEN_UTC), this.Store(manifest, "b.md", 1024, WRITTEN_UTC)];
        FileInfo[] newFiles = [this.CreateFile("c.md", 1024, WRITTEN_UTC), this.CreateFile("d.md", 1024, WRITTEN_UTC)];

        var candidates = RenamedFiles.FindCandidates(manifest, oldPaths, newFiles).Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(candidates.OldPaths, Has.Count.EqualTo(2));
            Assert.That(candidates.NewFiles, Has.Count.EqualTo(2));
            Assert.That(RenamedFiles.Pair(manifest, candidates, new Dictionary<string, string>()), Is.Empty, "Which file became which cannot be told, e.g., after unpacking an archive.");
        }
    }

    [Test]
    public void TheHashesOfTheContentsTellFilesWhichLookAlikeApart()
    {
        var manifest = new DataSourceEmbeddingManifest();
        var first = this.Store(manifest, "a.md", 1024, WRITTEN_UTC, "HASH-A");
        var second = this.Store(manifest, "b.md", 1024, WRITTEN_UTC, "HASH-B");
        var becameSecond = this.CreateFile("c.md", 1024, WRITTEN_UTC);
        var becameFirst = this.CreateFile("d.md", 1024, WRITTEN_UTC);
        var candidates = RenamedFiles.FindCandidates(manifest, [first, second], [becameSecond, becameFirst]).Single();

        var renamedFiles = RenamedFiles.Pair(manifest, candidates, new Dictionary<string, string>
        {
            [becameSecond.FullName] = "HASH-B",
            [becameFirst.FullName] = "HASH-A",
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(candidates.ComparesContent, Is.True);
            Assert.That(renamedFiles.ToDictionary(renamedFile => renamedFile.OldPath, renamedFile => renamedFile.File.FullName), Is.EquivalentTo(new Dictionary<string, string>
            {
                [first] = becameFirst.FullName,
                [second] = becameSecond.FullName,
            }));
        }
    }

    [Test]
    public void AFileWithAnotherContentIsNoRenameThoughItLooksAlike()
    {
        var manifest = new DataSourceEmbeddingManifest();
        var oldPath = this.Store(manifest, "notes.md", 1024, WRITTEN_UTC, "HASH-OLD");
        var other = this.CreateFile("other.md", 1024, WRITTEN_UTC);
        var candidates = RenamedFiles.FindCandidates(manifest, [oldPath], [other]).Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(RenamedFiles.Pair(manifest, candidates, new Dictionary<string, string> { [other.FullName] = "HASH-NEW" }), Is.Empty);
            Assert.That(RenamedFiles.Pair(manifest, candidates, new Dictionary<string, string>()), Is.Empty, "A file which could not be read is no rename either.");
        }
    }

    [Test]
    public void AStoredFileWithoutAnIdentityCannotMove()
    {
        var manifest = new DataSourceEmbeddingManifest();
        var oldPath = this.Store(manifest, "notes.md", 1024, WRITTEN_UTC);
        manifest.Files[oldPath] = manifest.Files[oldPath] with { ParentFileId = null };

        Assert.That(RenamedFiles.FindCandidates(manifest, [oldPath], [this.CreateFile("renamed.md", 1024, WRITTEN_UTC)]), Is.Empty);
    }

    [TestCase("indexed")]
    [TestCase("unfinished")]
    [TestCase("unreadable")]
    public void APathTheIndexKnowsIsNoNewName(string knownAs)
    {
        var manifest = new DataSourceEmbeddingManifest();
        var oldPath = this.Store(manifest, "notes.md", 1024, WRITTEN_UTC);
        var known = this.CreateFile("known.md", 1024, WRITTEN_UTC);
        switch (knownAs)
        {
            case "indexed":
                manifest.Files[known.FullName] = manifest.Files[oldPath] with { ParentFileId = IndexedDocumentIds.CreateParentId(DATA_SOURCE_ID, known.FullName) };
                break;

            case "unfinished":
                manifest.UnfinishedFiles.Add(known.FullName);
                break;

            default:
                manifest.PermanentFailures[known.FullName] = new PermanentIndexingFailureRecord("FINGERPRINT", FileExtractionErrorCode.NO_CONTENT, "No text.", DateTimeOffset.UnixEpoch);
                break;
        }

        Assert.That(RenamedFiles.FindCandidates(manifest, [oldPath], [known]), Is.Empty, "A row moved there would meet the row the index has.");
    }

    private string Store(DataSourceEmbeddingManifest manifest, string name, long size, DateTime lastWriteUtc, string? contentHash = null)
    {
        var path = Path.Combine(this.testRoot, name);
        manifest.Files[path] = new EmbeddedFileRecord("FINGERPRINT", size, new DateTimeOffset(lastWriteUtc), DateTimeOffset.UnixEpoch, 3,
            RelativePath: name, ParentFileId: IndexedDocumentIds.CreateParentId(DATA_SOURCE_ID, path), ContentHash: contentHash);

        return path;
    }

    private FileInfo CreateFile(string relativePath, int size, DateTime lastWriteUtc)
    {
        var path = Path.Combine(this.testRoot, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[size]);
        File.SetLastWriteTimeUtc(path, lastWriteUtc);
        return new FileInfo(path);
    }
}