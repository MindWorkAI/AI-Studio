using AIStudio.Tools.Rust;
using AIStudio.Tools.Tables;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Checks what a model learns about formulas which cannot be computed.
/// </summary>
[TestFixture]
public sealed class FormulaIssueReportTests
{
    private const string FALLBACK = "The tool cannot compute the formula.";

    private static readonly TableData TABLE = new([new("Text", TableColumnType.TEXT), new("Wert", TableColumnType.NUMBER)], [..Enumerable.Range(2, 30).Select(row => (IReadOnlyList<string>)["", $"=SUMME(A{row};A2)"])]);

    [Test]
    public void TheSameMistakeIsReportedOnceWithItsCells()
    {
        var refusal = Refuse(
        [
            new(FormulaIssueCode.FUNCTION_NOT_AVAILABLE, new(2, 2), "SUMME", null, []),
            new(FormulaIssueCode.RESULT_IS_ERROR, new(3, 2), "#DIV/0!", null, []),
            ..Enumerable.Range(4, 8).Select(row => new FormulaIssue(FormulaIssueCode.FUNCTION_NOT_AVAILABLE, new(row, 2), "SUMME", null, [])),
        ]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal, Does.StartWith("The table reaches from A1 to B31, where row 1 is the header, and cannot be computed. "));
            Assert.That(refusal, Does.Contain("B2 ('=SUMME(A2;A2)'), B4, B5, B6, B7, and 4 more: The function SUMME is not available. B3 ('=SUMME(A3;A2)'): The result is #DIV/0!."));
            Assert.That(refusal, Does.EndWith("A formula has the English names of the functions, commas between arguments, and a point before decimals, whatever the language of the user."));
        }
    }

    [Test]
    public void ManyDifferentMistakesStayReadable()
    {
        var refusal = Refuse([..Enumerable.Range(2, 30).Select(row => new FormulaIssue(FormulaIssueCode.OUTSIDE_TABLE, new(row, 2), $"Z{row}", null, []))]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal, Does.Contain("Z11 lies outside of the table.").And.Not.Contain("Z12"));
            Assert.That(refusal, Does.EndWith("The number of further problems is 20."), "The notation is not what is wrong here.");
        }
    }

    [Test]
    public void AProblemWithoutACellStandsAlone() => Assert.That(Refuse([new(FormulaIssueCode.TOO_MUCH_WORK, null, string.Empty, null, [])]), Does.EndWith("cannot be computed. All formulas together read so many cells that computing them would take too long."));

    [TestCase(FormulaIssueCode.SYNTAX_ERROR, "(", null, "An opening parenthesis lacks")]
    [TestCase(FormulaIssueCode.SYNTAX_ERROR, ")", null, "A closing parenthesis lacks")]
    [TestCase(FormulaIssueCode.SYNTAX_ERROR, "", 10, "from its character 10 on")]
    [TestCase(FormulaIssueCode.SYNTAX_ERROR, "", null, "The formula makes no sense.")]
    [TestCase(FormulaIssueCode.NOT_SUPPORTED, "{ }", null, "this part of the formula: { }.")]
    [TestCase(FormulaIssueCode.NOT_SUPPORTED, "", null, "a part of the formula.")]
    [TestCase(FormulaIssueCode.UNKNOWN_NAME, "Zinssatz", null, "The name 'Zinssatz' belongs neither to a function nor to a value of argument 'inputs'.")]
    [TestCase(FormulaIssueCode.RANGE_NOT_ALLOWED, "=", null, "The result would be several cells")]
    [TestCase(FormulaIssueCode.RANGE_NOT_ALLOWED, "ABS", null, "where ABS takes a single value")]
    public void TheSubjectDecidesAboutTheWords(FormulaIssueCode code, string subject, int? character, string expectedText) => Assert.That(Refuse([new(code, new(2, 2), subject, character, [])]), Does.Contain(expectedText));

    [Test]
    public void ACircleNamesItsCells()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Refuse([new(FormulaIssueCode.CIRCULAR_REFERENCE, new(2, 2), string.Empty, null, [new(2, 2), new(3, 2)])]), Does.Contain("The formula depends on its own result through the cells B2, B3."));
            Assert.That(Refuse([new(FormulaIssueCode.CIRCULAR_REFERENCE, new(2, 2), string.Empty, null, [new(2, 2)])]), Does.Contain("The formula depends on its own result."));
        }
    }

    [Test]
    public void EveryIssueHasASentenceOfItsOwn()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var code in Enum.GetValues<FormulaIssueCode>())
                Assert.That(Refuse([new(code, new(2, 2), "X", null, [new(3, 2)])]), code is FormulaIssueCode.UNKNOWN ? Does.Contain(FALLBACK) : Does.Not.Contain(FALLBACK), code.ToString());
        }
    }

    private static string Refuse(IReadOnlyList<FormulaIssue> issues)
    {
        var report = new FormulaIssueReport(TABLE);
        foreach (var issue in issues)
            report.Add(issue);

        return Assert.Throws<ArgumentException>(report.ThrowIfAny)!.Message;
    }
}