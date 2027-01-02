using System.Text;
using System.Text.RegularExpressions;

namespace AIStudio.Tests.Tools.PluginSystem;

/// <summary>
/// Checks that a translation keeps the placeholders of its text, such as {0}.
/// </summary>
/// <remarks>
/// A model writes the translations, and it may lose a brace. Filling in such a text throws an exception right where the user
/// should read it.
/// </remarks>
[TestFixture]
public sealed partial class TranslatedPlaceholdersTests
{
    private static IEnumerable<string> LanguagePlugins() => Directory.EnumerateDirectories(LanguageFiles.PLUGINS_DIRECTORY).Select(path => Path.GetFileName(path));

    [TestCaseSource(nameof(LanguagePlugins))]
    public async Task EveryTranslationKeepsThePlaceholdersOfItsText(string pluginDirectory)
    {
        var collected = await LanguageFiles.ReadCollectedTextsAsync();
        var translations = (await LanguageFiles.ReadPluginTextsAsync(pluginDirectory)).Where(entry => collected.ContainsKey(entry.Key)).ToList();
        var broken = translations
            .Where(entry => !KeepsPlaceholders(collected[entry.Key], entry.Value))
            .Select(entry => $"{entry.Key}: {entry.Value}")
            .ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(translations, Has.Count.GreaterThan(5000), "The test found too few translations to be looking at the texts of the app.");
            Assert.That(broken, Is.Empty, "These translations lack a placeholder of their text, have another one, or cannot be filled in.");
        }
    }

    [TestCase("A link leads to '{0}'.", "Ein Link führt zu „{0}“.", true)]
    [TestCase("The text names '{1}', but the link leads to '{0}'.", "Der Link führt zu „{0}“, der Text nennt „{1}“.", true)]
    [TestCase("A link leads to '{0}'.", "Ein Link führt zu „{0“.", false)]
    [TestCase("A link leads to '{0}'.", "Ein Link führt zu „{1}“.", false)]
    [TestCase("A link leads to '{0}'.", "Ein Link führt zu „{0}“ {.", false)]
    [TestCase("Write {{content}} into the template.", "Schreiben Sie {{content}} in die Vorlage.", true)]
    public void AMissingOrBrokenPlaceholderIsFound(string text, string translation, bool keepsPlaceholders) => Assert.That(KeepsPlaceholders(text, translation), Is.EqualTo(keepsPlaceholders));

    /// <summary>
    /// Whether a translation has the same placeholders as its text, in any order, and can be filled in like it.
    /// </summary>
    private static bool KeepsPlaceholders(string text, string translation)
    {
        var placeholders = PlaceholdersOf(text);
        if (!placeholders.SetEquals(PlaceholdersOf(translation)))
            return false;

        // A text without placeholders is never filled in, so its braces are only signs:
        return placeholders.Count is 0 || CanBeFilledIn(translation);
    }

    private static HashSet<string> PlaceholdersOf(string text) => PlaceholderRegex().Matches(text).Select(match => match.Groups["index"].Value).ToHashSet(StringComparer.Ordinal);

    private static bool CanBeFilledIn(string text)
    {
        try
        {
            _ = CompositeFormat.Parse(text);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    [GeneratedRegex(@"(?<!\{)\{(?<index>\d+)[^{}]*\}")]
    private static partial Regex PlaceholderRegex();
}