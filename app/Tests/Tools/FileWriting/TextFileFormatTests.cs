using AIStudio.Tools.FileSearch;
using AIStudio.Tools.FileWriting;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Checks which files hold text, and how it is written so that the programs which open the file read it.
/// </summary>
[TestFixture]
public sealed class TextFileFormatTests
{
    [TestCase("Bericht.md", false, false, false)]
    [TestCase("main.py", false, false, false)]
    [TestCase("Makefile", false, false, false)]
    [TestCase("Umsätze.csv", true, false, true)]
    [TestCase("Umsätze.TSV", true, false, true)]
    [TestCase("skript.ps1", true, false, false)]
    [TestCase("Modul.psm1", true, false, false)]
    [TestCase("start.bat", false, true, false)]
    [TestCase("start.CMD", false, true, false)]
    public void TheNameOfAFileDecidesHowItsTextIsWritten(string name, bool hasByteOrderMark, bool hasWindowsLineEndings, bool isTable)
    {
        var format = TextFileFormat.Of(Target(name, name));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(format.Encoding.Preamble.Length > 0, Is.EqualTo(hasByteOrderMark));
            Assert.That(format.NeedsWindowsLineEndings, Is.EqualTo(hasWindowsLineEndings));
            Assert.That(format.IsTable, Is.EqualTo(isTable));
        }
    }

    [Test]
    public void ATableBehindALinkOfAnotherNameIsATable() => Assert.That(TextFileFormat.Of(Target("Aktuell.txt", "Umsätze.csv")).IsTable, Is.True);

    [TestCase("Bericht.docx", true)]
    [TestCase("Vorlage.dotx", true)]
    [TestCase("Bericht.PDF", true)]
    [TestCase("Alt.doc", true)]
    [TestCase("Tabelle.xlsx", true)]
    [TestCase("Bild.JPG", true)]
    [TestCase("Ton.mp3", true)]
    [TestCase("Archiv.tar.gz", true)]
    [TestCase("Bibliothek.dll", true)]
    [TestCase("Zeichnung.svg", false)]
    [TestCase("Seite.html", false)]
    [TestCase("Quelle.tex", false)]
    [TestCase("daten.unbekannt", false)]
    [TestCase("README", false)]
    public void OnlyFilesWhichSurelyHoldNoTextAreRefused(string name, bool isBinary) => Assert.That(BinaryFiles.IsBinary(name), Is.EqualTo(isBinary));

    private static FileWriteTarget Target(string name, string physicalName)
    {
        var folder = Path.GetTempPath();
        return new(new FileSearchRoot("Projekte", folder, false, FileSearchRootKind.CHAT), $"Projekte/{name}", Path.Combine(folder, name), Path.Combine(folder, physicalName));
    }
}