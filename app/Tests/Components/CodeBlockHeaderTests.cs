using AIStudio.Components;

namespace AIStudio.Tests.Components;

/// <summary>
/// Checks which name the header of a code block shows for its language, see CodeBlockHeader.LabelOf.
/// </summary>
[TestFixture]
public sealed class CodeBlockHeaderTests
{
    [TestCase("csharp", "C#", Description = "A known language shows its name, not what the model wrote.")]
    [TestCase("py", "Python")]
    [TestCase("Python3", "Python", Description = "Models do not agree on the case.")]
    [TestCase("bash", "Shell")]
    [TestCase("html", "HTML", Description = "A format AI Studio writes shows its name as well.")]
    [TestCase("tex", "LaTeX")]
    [TestCase("md", "Markdown")]
    [TestCase("csv", "CSV")]
    [TestCase("brainfuck", "brainfuck", Description = "An unknown language keeps the name the model wrote.")]
    public void ALanguageShowsItsName(string language, string expected) =>
        Assert.That(CodeBlockHeader.LabelOf(language), Is.EqualTo(expected));

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void ABlockWithoutALanguageShowsNoName(string? language) =>
        Assert.That(CodeBlockHeader.LabelOf(language), Is.Null, "A guess would mislead more than no name.");
}