using System.Globalization;

using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Tables;

namespace AIStudio.Tests.Tools.CalculationResults;

/// <summary>
/// Checks how the user reads the values of a stored result, and what is said about them.
/// </summary>
[TestFixture]
public sealed class StoredResultTextsForUserTests
{
    private static readonly CalculationResultRow EXACT = new() { Exact = ["1/3"], Decimals = ["0.333333333333333"] };

    private static readonly CalculationResultRow NUMERICAL = new() { Decimals = ["0.333333333333333"] };

    [TestCase("1.5", "1,5")]
    [TestCase("-1234567.25", "-1234567,25")]
    [TestCase("6.02214076e+23", "6,02214076e+23")]
    [TestCase("1.5 - 2.25i", "1,5 - 2,25i")]
    [TestCase("-2.5i", "-2,5i")]
    [TestCase("sqrt(2)/3", "sqrt(2)/3")]
    [TestCase("1.5*x", "1.5*x", Description = "The syntax of a formula is the same in every language.")]
    [TestCase(null, "–")]
    public void AValueHasTheDecimalMarkOfTheLanguage(string? value, string expected) => Assert.That(StoredResultTextsForUser.OfValue(value, CultureInfo.GetCultureInfo("de-DE")), Is.EqualTo(expected));

    [TestCase(TableColumnType.NUMBER, "1.5", "1,5")]
    [TestCase(TableColumnType.NUMBER, "damaged", "damaged")]
    [TestCase(TableColumnType.DATE, "2026-12-25", "25.12.2026")]
    [TestCase(TableColumnType.DATE, "2026-13-25", "2026-13-25", Description = "Somebody changed the file.")]
    [TestCase(TableColumnType.BOOLEAN, "true", "Yes")]
    [TestCase(TableColumnType.BOOLEAN, "false", "No")]
    [TestCase(TableColumnType.TEXT, "1.5", "1.5")]
    [TestCase(TableColumnType.TEXT, null, "–")]
    public void ACellIsWordedByTheTypeOfItsColumn(object type, string? cell, string expected) => Assert.That(StoredResultTextsForUser.OfCell((TableColumnType)type, null, cell, CultureInfo.GetCultureInfo("de-DE")), Is.EqualTo(expected));

    [TestCase("-1234.5", "-1.234,50 €")]
    [TestCase("damaged", "damaged")]
    [TestCase(null, "–")]
    public void AnAmountOfMoneyIsShownWithTheFormatOfItsColumn(string? cell, string expected)
    {
        var euro = TableNumberFormat.TryRead("#,##0.00 €", out var format) ? format : throw new AssertionException("The format is unknown.");
        Assert.That(StoredResultTextsForUser.OfCell(TableColumnType.NUMBER, euro, cell, CultureInfo.GetCultureInfo("de-DE")), Is.EqualTo(expected));
    }

    [Test]
    public void ALongValueIsShortened() => Assert.That(StoredResultTextsForUser.OfValue(new('x', 10_000), CultureInfo.InvariantCulture), Has.Length.LessThan(70));

    private static IEnumerable<TestCaseData> Descriptions()
    {
        CalculationResultHeader header = new() { Kind = CalculationResultKind.VECTOR, RowCount = 300, ColumnCount = 1, Verification = SymbolicVerification.PASSED };
        yield return new(header with { Digits = 15, Verification = SymbolicVerification.PROVED }, EXACT, "The values are exact, and their decimal numbers have 15 significant digits. The result is proved.");
        yield return new(header with { Condition = "x <> 0" }, new CalculationResultRow { Exact = ["x"] }, "The values are exact. The result holds under this condition: x <> 0. The result passed a numerical check.");
        yield return new(header with { Digits = 15, Error = 3.2e-14 }, NUMERICAL, "The values were computed numerically. Each of them is off by at most 3.2e-14. The result passed a numerical check.");
        yield return new(header with { Digits = 12 }, NUMERICAL, "The values were computed numerically, with 12 significant digits. The result passed a numerical check.");
        yield return new(header with { Verification = SymbolicVerification.NOT_POSSIBLE }, NUMERICAL, "The values were computed numerically. How accurate they are is not known. The result could not be checked.");
        yield return new(header with { Kind = CalculationResultKind.TABLE, RowCount = 1_048_575, FullRowCount = 2_000_000 }, new CalculationResultRow { Cells = ["1"] }, "The table had 2,000,000 rows, and the first 1,048,575 of them were stored. The result passed a numerical check.");
    }

    [TestCaseSource(nameof(Descriptions))]
    public void TheUserReadsHowAccurateAResultIs(CalculationResultHeader header, CalculationResultRow row, string expected) => Assert.That(StoredResultTextsForUser.Describe(header, row), Is.EqualTo(expected));
}