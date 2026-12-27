using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

using AIStudio.Tools.Rust;
using AIStudio.Tools.Tables;

namespace AIStudio.Tests.Tools.Tables;

/// <summary>
/// Checks that the app knows what the runtime says about formulas.
/// </summary>
/// <remarks>
/// A code the app does not know would reach the model without a reason, and a function missing here would never be used,
/// while nothing else would tell. The tests read both from the source of the runtime.
/// </remarks>
[TestFixture]
public sealed class FormulaRuntimeAgreementTests
{
    [Test]
    public void BothKnowTheSameIssues()
    {
        var source = ReadRuntimeSource("issue.rs");
        var codes = Regex.Match(source, @"pub enum FormulaIssueCode \{(.+?)\n\}", RegexOptions.Singleline).Groups[1].Value;
        var expected = Regex.Matches(codes, "^    ([A-Z][A-Za-z]+),$", RegexOptions.Multiline).Select(match => Regex.Replace(match.Groups[1].Value, "(?<=[a-z])(?=[A-Z])", "_").ToUpperInvariant());

        Assert.That(Enum.GetNames<FormulaIssueCode>().Except([nameof(FormulaIssueCode.UNKNOWN)]), Is.EquivalentTo(expected));
    }

    [Test]
    public void BothKnowTheSameFunctions()
    {
        var expected = Regex.Matches(ReadRuntimeSource("functions.rs"), """^    Function::new\("([A-Z0-9.]+)",""", RegexOptions.Multiline).Select(match => match.Groups[1].Value).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(expected, Has.Count.GreaterThan(100), "The test found the list.");
            Assert.That(TableFormulaFunctions.NAMES, Is.EqualTo(expected));
        }
    }

    private static string ReadRuntimeSource(string fileName, [CallerFilePath] string sourceFilePath = "") => File.ReadAllText(Path.Combine(Path.GetDirectoryName(sourceFilePath)!, "..", "..", "..", "..", "runtime", "src", "spreadsheet_formulas", fileName)).ReplaceLineEndings("\n");
}