using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

using AIStudio.Tools.Rust;

namespace AIStudio.Tests.Tools.Tables;

/// <summary>
/// Checks that the app knows what the runtime says about formulas.
/// </summary>
/// <remarks>
/// A code the app does not know would reach the model without a reason, and nothing else would tell. The test reads the
/// codes from the source of the runtime.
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

    private static string ReadRuntimeSource(string fileName, [CallerFilePath] string sourceFilePath = "") => File.ReadAllText(Path.Combine(Path.GetDirectoryName(sourceFilePath)!, "..", "..", "..", "..", "runtime", "src", "spreadsheet_formulas", fileName)).ReplaceLineEndings("\n");
}