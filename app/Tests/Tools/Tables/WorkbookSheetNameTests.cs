using System.Text;

using AIStudio.Tools.Tables;

namespace AIStudio.Tests.Tools.Tables;

/// <summary>
/// Checks that a sheet gets a name with which Excel opens the file.
/// </summary>
[TestFixture]
public sealed class WorkbookSheetNameTests
{
    [TestCase("Umsätze 2026 日本", true)]
    [TestCase("Q1's", true)]
    [TestCase("1234567890123456789012345678901", true)]
    [TestCase("12345678901234567890123456789012", false)]
    [TestCase("", false)]
    [TestCase(" ", false)]
    [TestCase("Q1/Q2", false)]
    [TestCase("[Q1]", false)]
    [TestCase("Was?", false)]
    [TestCase("a\nb", false)]
    [TestCase("'Q1", false)]
    [TestCase("Q1'", false)]
    [TestCase("history", false)]
    public void ExcelAllowsOnlySomeNames(string name, bool expected) => Assert.That(WorkbookSheetName.IsValid(name), Is.EqualTo(expected));

    [TestCase("Ablage/Berichte/Umsätze 2026.xlsx", "Umsätze 2026")]
    [TestCase("Ablage/Umsätze [Entwurf].xlsx", "Umsätze Entwurf")]
    [TestCase("Ablage/'Q1'.xlsx", "Q1")]
    [TestCase("Ablage/History.xlsx", "Sheet1")]
    [TestCase("Ablage/[].xlsx", "Sheet1")]
    [TestCase("Ablage/Eine Übersicht mit einem sehr langen Namen.xlsx", "Eine Übersicht mit einem seh...")]
    public void WithoutANameTheSheetIsNamedAfterItsFile(string path, string expected)
    {
        var name = WorkbookSheetName.OfFile(path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(name, Is.EqualTo(expected));
            Assert.That(WorkbookSheetName.IsValid(name), Is.True);
            Assert.That(WorkbookSheetName.OfFile(path.Normalize(NormalizationForm.FormD)), Is.EqualTo(expected), "On a Mac, the name of a file may hold a decomposed umlaut.");
        }
    }

    [Test]
    public void ACutNeverSplitsAnEmoji() => Assert.That(WorkbookSheetName.OfFile($"{new string('a', 27)}😀😀😀.xlsx"), Is.EqualTo($"{new string('a', 27)}..."));
}