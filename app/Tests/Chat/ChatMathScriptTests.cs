using System.Text.RegularExpressions;

using AIStudio.Tools;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks the script which typesets the formulas of a chat, as the release serves it.
/// </summary>
/// <remarks>
/// No test runs the script itself, since that takes a browser. A formula comes from a model, though,
/// which a prompt injection may steer, so what the script takes out of a formula must not get lost
/// unnoticed when somebody changes it.
/// </remarks>
[TestFixture]
public sealed partial class ChatMathScriptTests
{
    [GeneratedRegex(@"^const (?<name>[A-Z_]+) = \[(?<values>[^\]]*)\]", RegexOptions.Multiline)]
    private static partial Regex Lists();

    [GeneratedRegex("'(?<value>[^']*)'")]
    private static partial Regex Values();

    /// <summary>
    /// Reads the values of a constant of the script which lists texts.
    /// </summary>
    private static async Task<IReadOnlyList<string>> ReadListAsync(string name)
    {
        var script = await new WebRootFiles().ReadTextAsync("chat-math.js");
        var list = Lists().Matches(script).Single(match => match.Groups["name"].Value == name);
        return Values().Matches(list.Groups["values"].Value).Select(match => match.Groups["value"].Value).ToList();
    }

    [TestCase("href", Description = "Leads somewhere, or runs code.")]
    [TestCase("src", Description = "Loads an image.")]
    [TestCase("altimg", Description = "Loads an image.")]
    [TestCase("style", Description = "Covers the window, or loads an image.")]
    [TestCase("background", Description = "MathJax writes it into a style.")]
    [TestCase("class", Description = "Borrows the styles of the app.")]
    [TestCase("id", Description = "Takes the place of an element of the app.")]
    [TestCase("fontfamily", Description = "MathJax writes it into a style as it is, with whatever follows a semicolon.")]
    [TestCase("fontsize", Description = "MathJax writes it into a style as it is, with whatever follows a semicolon.")]
    [TestCase("fontweight", Description = "MathJax writes it into a style as it is, with whatever follows a semicolon.")]
    [TestCase("fontstyle", Description = "MathJax writes it into a style as it is, with whatever follows a semicolon.")]
    public async Task AFormulaLosesEveryAttributeWhichReachesBeyondIt(string attribute)
    {
        Assert.That(await ReadListAsync("FORBIDDEN_MATH_ATTRIBUTES"), Does.Contain(attribute));
    }
}