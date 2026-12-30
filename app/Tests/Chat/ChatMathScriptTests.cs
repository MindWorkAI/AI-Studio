using System.Text.RegularExpressions;

using AIStudio.Chat;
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
    private const string MATH_JAX_EXTENSION_FOLDER = $"{MATH_JAX_FOLDER}/input/tex/extensions";

    [GeneratedRegex(@"^const (?<name>[A-Z_]+) = \[(?<values>[^\]]*)\]", RegexOptions.Multiline)]
    private static partial Regex Lists();

    [GeneratedRegex("'(?<value>[^']*)'")]
    private static partial Regex Values();

    [GeneratedRegex(@"^const MATH_JAX_SUBSTITUTES = \{(?<entries>.*?)^\}", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex Substitutes();

    [GeneratedRegex(@"^\s*(?<name>[A-Za-z]+): '(?<value>[^']*)'", RegexOptions.Multiline)]
    private static partial Regex Entries();

    [GeneratedRegex("^const MATH_JAX_SCRIPT_SRC = '(?<path>[^']+)'", RegexOptions.Multiline)]
    private static partial Regex MathJaxPath();

    [GeneratedRegex(@"%%URL%%/(?<file>MathJax_[A-Za-z0-9-]+\.woff)")]
    private static partial Regex MathJaxFonts();

    [GeneratedRegex(@"""3\.\d+\.\d+""")]
    private static partial Regex MathJaxVersion();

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

    /// <summary>
    /// Checks the files of the extensions, since one missing file keeps MathJax from starting.
    /// </summary>
    /// <remarks>
    /// Every file of MathJax names the version it belongs to, which MathJax compares while loading.
    /// </remarks>
    [Test]
    public async Task TheReleaseServesEveryExtensionInTheVersionOfMathJax()
    {
        var version = MathJaxVersion().Match(await ReadMathJaxAsync()).Value;
        var extensions = await ReadListAsync("MATH_JAX_EXTENSIONS");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(version, Is.Not.Empty, "The test no longer finds the version in MathJax.");
            Assert.That(extensions, Does.Contain("mhchem"), "The test no longer finds the extensions in the script.");

            foreach (var extension in extensions)
                Assert.That(await new WebRootFiles().ReadTextAsync($"{MATH_JAX_EXTENSION_FOLDER}/{extension}.js"), Does.Contain(version), $"The release would not serve '{extension}' in the version of MathJax, so no chat would show a formula.");
        }
    }

    /// <summary>
    /// Whoever adds an extension decides as well what an exported LaTeX document needs for its commands.
    /// </summary>
    [Test]
    public async Task TheExportKnowsEveryExtension() => Assert.That(PandocFormulaRules.LATEX_SUPPORT.Select(support => support.Extension).Where(extension => extension.Length > 0), Is.EquivalentTo(await ReadListAsync("MATH_JAX_EXTENSIONS")));

    /// <summary>
    /// The chat and an export show the same formula, so both replace the same commands by the same ones.
    /// </summary>
    [Test]
    public async Task TheExportReplacesTheSameCommandsAsTheChat()
    {
        var script = await ReadScriptAsync();
        var substitutes = Entries().Matches(Substitutes().Match(script).Groups["entries"].Value)
            .Select(match => KeyValuePair.Create(match.Groups["name"].Value, match.Groups["value"].Value.Replace(@"\\", @"\")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PandocFormulaRules.SUBSTITUTES, Is.EquivalentTo(substitutes));
            Assert.That(script, Does.Contain("macros: MATH_JAX_SUBSTITUTES"));
        }
    }

    /// <summary>
    /// Only MathJax knows the substitutes, MudMarkdown would show the commands in red.
    /// </summary>
    [Test]
    public void AFormulaWithAReplacedCommandGoesToMathJax() => Assert.That(PandocFormulaRules.SUBSTITUTES.Keys.Where(command => !InlineFormula.NeedsMathJax($@"\{command}{{x}}")), Is.Empty);

    [TestCase("html", Description = "Its commands set addresses, styles, classes, and IDs.")]
    [TestCase("action", Description = "Its formulas react to clicks.")]
    [TestCase("autoload", Description = "It loads any other extension on demand.")]
    [TestCase("require", Description = "It loads any other extension on demand.")]
    public async Task AnExtensionWhichReachesBeyondAFormulaStaysOut(string extension)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await ReadListAsync("MATH_JAX_EXTENSIONS"), Does.Not.Contain(extension));
            Assert.That(new WebRootFiles().FileProvider.GetFileInfo($"{MATH_JAX_EXTENSION_FOLDER}/{extension}.js").Exists, Is.False);
        }
    }

    /// <summary>
    /// Both packages are part of MathJax itself, so leaving out their files is not enough.
    /// </summary>
    [Test]
    public async Task MathJaxLoadsNoExtensionOnDemand()
    {
        Assert.That(await ReadScriptAsync(), Does.Contain("'[-]': ['autoload', 'require']"));
    }

    [Test]
    public async Task MathJaxComesWithItsLicense()
    {
        Assert.That(await new WebRootFiles().ReadTextAsync($"{MATH_JAX_FOLDER}/LICENSE"), Does.Contain("Apache License"));
    }
}