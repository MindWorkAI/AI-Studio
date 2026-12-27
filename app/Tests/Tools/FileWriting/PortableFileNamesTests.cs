using System.Text;

using AIStudio.Tools.FileWriting;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Checks which names a model may give to a new file or folder.
/// </summary>
[TestFixture]
public sealed class PortableFileNamesTests
{
    [TestCase("Bericht.md")]
    [TestCase("ä ß € é ø ş ł ж 日本 한.txt")]
    [TestCase("a\u0308.txt")]
    [TestCase("😀.md")]
    [TestCase("تقرير.md")]
    [TestCase("console.log")]
    [TestCase("COM10.txt")]
    [TestCase("Makefile")]
    [TestCase("archive.tar.gz")]
    public void AnOrdinaryNameIsPortable(string name) => Assert.That(PortableFileNames.IsPortable(name), Is.True);

    [TestCase("")]
    [TestCase(" ")]
    [TestCase("Bericht.")]
    [TestCase("Bericht ")]
    [TestCase("...")]
    [TestCase("Bericht.txt:versteckt")]
    [TestCase("a<b.txt")]
    [TestCase("Was?.md")]
    [TestCase("*.md")]
    [TestCase("a|b.md")]
    [TestCase("a\"b.md")]
    [TestCase("a\nb.md")]
    [TestCase("a\u007fb.md")]
    [TestCase("Rechnung\u202efdp.exe")]
    [TestCase("Rechnung\u2067fdp.exe")]
    [TestCase("NUL")]
    [TestCase("nul.txt")]
    [TestCase("Con.tar.gz")]
    [TestCase("COM1.log")]
    [TestCase("LPT\u00b9")]
    [TestCase("aux .txt")]
    [TestCase("CONIN$")]
    public void ANameWhichASystemRefusesOrReadsOtherwiseIsNotPortable(string name) => Assert.That(PortableFileNames.IsPortable(name), Is.False);

    [Test]
    public void ALongNameLeavesRoomForTheTemporaryFile()
    {
        var longestName = new string('a', 218);
        var longestJapaneseNameOnLinux = string.Concat(Enumerable.Repeat("日", 72));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PortableFileNames.FitsAtomicWrite(longestName), Is.True);
            Assert.That(PortableFileNames.FitsAtomicWrite(longestName + "a"), Is.False, "The file itself would fit, but not the temporary one next to it.");
            Assert.That(Encoding.UTF8.GetByteCount(longestJapaneseNameOnLinux), Is.EqualTo(216));
            Assert.That(PortableFileNames.FitsAtomicWrite(longestJapaneseNameOnLinux), Is.True);
            Assert.That(PortableFileNames.FitsAtomicWrite(longestJapaneseNameOnLinux + "日"), Is.EqualTo(!OperatingSystem.IsLinux()), "Linux counts bytes, and each of these characters takes three.");
        }
    }

    [Test]
    public async Task TheSuffixOfATemporaryFileIsAsLongAsItsConstantSays()
    {
        var folder = Directory.CreateTempSubdirectory("ai-studio-atomic-suffix-");
        try
        {
            var target = Path.Combine(folder.FullName, "a");
            var temporaryName = string.Empty;
            await AIStudio.Tools.AtomicFile.WriteAsync(target, (_, _) =>
            {
                temporaryName = Path.GetFileName(Directory.EnumerateFiles(folder.FullName).Single());
                return Task.CompletedTask;
            }, CancellationToken.None);

            Assert.That(temporaryName, Has.Length.EqualTo("a".Length + AIStudio.Tools.AtomicFile.TEMPORARY_SUFFIX_LENGTH));
        }
        finally
        {
            folder.Delete(true);
        }
    }
}