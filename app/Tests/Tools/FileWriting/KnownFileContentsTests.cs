using AIStudio.Tools.FileReading;
using AIStudio.Tools.FileWriting;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Checks what counts as known of a file, so that no tool replaces one whose content the AI has not seen.
/// </summary>
[TestFixture]
public sealed class KnownFileContentsTests
{
    private string folder = string.Empty;

    [SetUp]
    public void CreateFolder() => this.folder = Directory.CreateTempSubdirectory("ai-studio-known-files-").FullName;

    [TearDown]
    public void DeleteFolder() => Directory.Delete(this.folder, true);

    [Test]
    public void AFileNobodyReadIsNotKnown() => Assert.That(KnownFileContents.KnowledgeOf([]), Is.EqualTo(FileContentKnowledge.NONE));

    [Test]
    public void AFileReadToItsEndIsKnownAsAWhole()
    {
        var sheets = new[] { Part(At(1), At(1, sheet: 1)), Part(At(1, sheet: 1), At(1, sheet: 2)), Part(At(1, sheet: 2), null) };
        using (Assert.EnterMultipleScope())
        {
            Assert.That(KnownFileContents.KnowledgeOf([KnownFilePart.WHOLE_FILE]), Is.EqualTo(FileContentKnowledge.WHOLE));
            Assert.That(KnownFileContents.KnowledgeOf([Part(At(1), At(41)), Part(At(41), null)]), Is.EqualTo(FileContentKnowledge.WHOLE));
            Assert.That(KnownFileContents.KnowledgeOf([Part(At(1), At(41)), Part(At(30), null)]), Is.EqualTo(FileContentKnowledge.WHOLE), "The parts overlap.");
            Assert.That(KnownFileContents.KnowledgeOf([Part(At(1), At(4, skipped: 100)), Part(At(4, skipped: 100), null)]), Is.EqualTo(FileContentKnowledge.WHOLE), "The first part ended inside a long line.");
            Assert.That(KnownFileContents.KnowledgeOf(sheets), Is.EqualTo(FileContentKnowledge.WHOLE));
            Assert.That(KnownFileContents.KnowledgeOf([..sheets.Reverse()]), Is.EqualTo(FileContentKnowledge.WHOLE), "The model may read the sheets in any order.");
        }
    }

    [Test]
    public void AGapAnywhereLeavesTheFileKnownInPart()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(KnownFileContents.KnowledgeOf([Part(At(1), At(41))]), Is.EqualTo(FileContentKnowledge.PART), "The end is missing.");
            Assert.That(KnownFileContents.KnowledgeOf([Part(At(41), null)]), Is.EqualTo(FileContentKnowledge.PART), "The beginning is missing.");
            Assert.That(KnownFileContents.KnowledgeOf([Part(At(1), At(41)), Part(At(43), null)]), Is.EqualTo(FileContentKnowledge.PART), "Two lines in the middle are missing.");
            Assert.That(KnownFileContents.KnowledgeOf([Part(At(1), At(1, sheet: 1)), Part(At(1, sheet: 2), null)]), Is.EqualTo(FileContentKnowledge.PART), "A sheet in the middle is missing.");
            Assert.That(KnownFileContents.KnowledgeOf([Part(At(1), At(4)), Part(At(2, skipped: 9_000), null)]), Is.EqualTo(FileContentKnowledge.PART), "Nobody knows over how many lines the characters reach.");
            Assert.That(KnownFileContents.KnowledgeOf([Part(At(1), At(1)), Part(At(1), At(1))]), Is.EqualTo(FileContentKnowledge.PART), "Parts which lead nowhere come to an end.");
        }
    }

    [Test]
    public void WhatACallReadCountsOnlyOnceItsRoundIsOver()
    {
        var file = this.CreateFile("Notiz.md", "alt");
        var contents = new KnownFileContents();

        contents.Add([new(file, [KnownFilePart.WHOLE_FILE])]);
        var duringTheRound = contents.FindParts(file);
        var afterwards = contents.FindPartsAfterThisRound(file);
        contents.EndRound();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(duringTheRound, Is.Empty, "The model wrote all calls of the round before it saw a result.");
            Assert.That(afterwards, Is.EqualTo(new[] { KnownFilePart.WHOLE_FILE }));
            Assert.That(contents.FindParts(file), Is.EqualTo(new[] { KnownFilePart.WHOLE_FILE }));
        }
    }

    [Test]
    public void AChangedFileIsNoLongerKnown()
    {
        var file = this.CreateFile("Notiz.md", "alt");
        var other = this.CreateFile("Andere.md", "alt");
        var contents = new KnownFileContents();
        contents.Add([new(file, [KnownFilePart.WHOLE_FILE])]);
        contents.EndRound();

        // As long as before, so that only the time tells:
        this.CreateFile("Notiz.md", "neu");
        File.SetLastWriteTimeUtc(file.PhysicalPath, file.LastWriteUtc.AddSeconds(1));
        var changed = FileState.Read(file.PhysicalPath)!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(contents.FindParts(file), Has.Count.EqualTo(1));
            Assert.That(contents.FindParts(changed), Is.Empty);
            Assert.That(contents.FindParts(other with { LastWriteUtc = file.LastWriteUtc }), Is.Empty, "Another file of the same size and time is still another file.");
        }
    }

    [Test]
    public void EveryWayToAFileLeadsToTheSameFile()
    {
        var file = this.CreateFile("Prüfung ä.md", "alt");
        var decomposed = file with { PhysicalPath = file.PhysicalPath.Normalize(System.Text.NormalizationForm.FormD) };
        var otherCase = file with { PhysicalPath = file.PhysicalPath.Replace("Prüfung", "prüfung") };
        var link = Path.Combine(this.folder, "Verweis.md");
        if (!OperatingSystem.IsWindows())
            File.CreateSymbolicLink(link, file.PhysicalPath);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(decomposed.IsUnchangedFrom(file), Is.True, "macOS hands names over with decomposed letters.");
            Assert.That(otherCase.IsUnchangedFrom(file), Is.EqualTo(!OperatingSystem.IsLinux()), "On Linux, both names may stand next to each other.");
            if (!OperatingSystem.IsWindows())
                Assert.That(FileState.Read(link), Is.EqualTo(file));

            Assert.That(FileState.Read(Path.Combine(this.folder, "Fehlt.md")), Is.Null);
        }
    }

    private static KnownFilePart Part(FilePosition from, FilePosition? next) => new(from, next);

    private static FilePosition At(int unit, int sheet = 0, int skipped = 0) => new(sheet, unit, skipped);

    private FileState CreateFile(string name, string content)
    {
        var path = Path.Combine(this.folder, name);
        File.WriteAllText(path, content);
        return FileState.Read(path)!;
    }
}