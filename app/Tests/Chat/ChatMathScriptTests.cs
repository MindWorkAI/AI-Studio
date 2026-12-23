using System.Text.RegularExpressions;

using AIStudio.Tools;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks the script which typesets the formulas of a chat, and the files of MathJax it loads, as the
/// release serves them.
/// </summary>
/// <remarks>
/// No test runs the script itself, since that takes a browser. A formula comes from a model, though,
/// which a prompt injection may steer, so what the script takes out of a formula must not get lost
/// unnoticed when somebody changes it. A missing file of MathJax would be just as quiet: the chat
/// would show the source of every formula instead.
/// </remarks>
[TestFixture]
public sealed partial class ChatMathScriptTests
{
    private const string MATH_JAX_FOLDER = "mathjax";
    private const string MATH_JAX_FONT_FOLDER = $"{MATH_JAX_FOLDER}/output/chtml/fonts/woff-v2";

    [GeneratedRegex(@"^const (?<name>[A-Z_]+) = \[(?<values>[^\]]*)\]", RegexOptions.Multiline)]
    private static partial Regex Lists();

    [GeneratedRegex("'(?<value>[^']*)'")]
    private static partial Regex Values();

    [GeneratedRegex("^const MATH_JAX_SCRIPT_SRC = '(?<path>[^']+)'", RegexOptions.Multiline)]
    private static partial Regex MathJaxPath();

    [GeneratedRegex(@"%%URL%%/(?<file>MathJax_[A-Za-z0-9-]+\.woff)")]
    private static partial Regex MathJaxFonts();

    private static Task<string> ReadScriptAsync() => new WebRootFiles().ReadTextAsync("chat-math.js");

    /// <summary>
    /// Reads MathJax from where the script loads it.
    /// </summary>
    private static async Task<string> ReadMathJaxAsync() => await new WebRootFiles().ReadTextAsync(MathJaxPath().Match(await ReadScriptAsync()).Groups["path"].Value);

    /// <summary>
    /// Reads the values of a constant of the script which lists texts.
    /// </summary>
    private static async Task<IReadOnlyList<string>> ReadListAsync(string name)
    {
        var list = Lists().Matches(await ReadScriptAsync()).Single(match => match.Groups["name"].Value == name);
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

    [Test]
    public async Task TheReleaseServesMathJaxItself()
    {
        Assert.That(await ReadMathJaxAsync(), Is.Not.Empty, "The release would not serve MathJax, so no chat would show a formula.");
    }

    [Test]
    public async Task TheReleaseServesEveryFontOfMathJax()
    {
        var files = new WebRootFiles().FileProvider;
        var fonts = MathJaxFonts().Matches(await ReadMathJaxAsync()).Select(match => match.Groups["file"].Value).Distinct().ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(fonts, Is.Not.Empty, "The test no longer finds the names of the fonts in MathJax.");
            Assert.That(fonts.Where(font => !files.GetFileInfo($"{MATH_JAX_FONT_FOLDER}/{font}").Exists), Is.Empty, "The formulas would miss the signs of these fonts.");
        }
    }

    [Test]
    public async Task MathJaxComesWithItsLicense()
    {
        Assert.That(await new WebRootFiles().ReadTextAsync($"{MATH_JAX_FOLDER}/LICENSE"), Does.Contain("Apache License"));
    }
}