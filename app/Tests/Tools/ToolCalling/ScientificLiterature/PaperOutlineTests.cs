using System.Text.Json.Nodes;

using AIStudio.Tools.FileReading;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

namespace AIStudio.Tests.Tools.ToolCalling.ScientificLiterature;

/// <summary>
/// Checks what a model reads about the sections of a paper, and which one names a passage to the user.
/// </summary>
[TestFixture]
public sealed class PaperOutlineTests
{
    private static readonly PaperOutline PAPER = new(
    [
        EntryOf("Abstract", 6, 1),
        EntryOf("1 Introduction", 2, 5),
        EntryOf("2 Method", 2, 20),
        EntryOf("2.1 Größen", 3, 22),
        EntryOf("2.1.1 Annahmen", 4, 30),
        EntryOf("Zero-shot", 5, 40),
        EntryOf("3 Results", 2, 60),
    ], FileReadUnit.LINE, false);

    [Test]
    public void TheOutlineNamesWhereEachSectionStartsAndEnds()
    {
        var outline = DescriptionOf(PAPER)["outline"]!.AsArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outline.Select(TitleOf), Is.EqualTo(new[] { "1 Introduction", "2 Method", "2.1 Größen", "2.1.1 Annahmen", "3 Results" }), "Three levels are enough to find a section.");
            Assert.That(outline.Select(RangeOf), Is.EqualTo(new[] { "5-19", "20-59", "22-59", "30-59", "60-" }), "A section holds what is below it, and nothing follows the last one.");
            Assert.That(DescriptionOf(PAPER)["outline_has_more"], Is.Null);
        }
    }

    [Test]
    public void ThePageOnWhichTheNextSectionStartsBelongsToBoth()
    {
        var bookmarks = new PaperOutline([EntryOf("1 Introduction", 1, 1), EntryOf("1.1 Größen", 2, 1), EntryOf("Figure 1", 1, null), EntryOf("2 Method", 1, 3), EntryOf("Cover", 1, 1), EntryOf("3 Results", 1, 3), EntryOf("4 Limits", 1, 8)], FileReadUnit.PAGE, false);

        Assert.That(DescriptionOf(bookmarks)["outline"]!.AsArray().Select(RangeOf), Is.EqualTo(new[] { "1-3", "1-3", "-", "3-3", "1-3", "3-8", "8-" }), "A bookmark may lead nowhere, or back.");
    }

    [Test]
    public void APaperWithoutHeadingsHasNoOutline() => Assert.That(DescriptionOf(PaperOutline.NONE), Is.Empty);

    [Test]
    public void ALongOutlineLosesItsLowestLevelFirst()
    {
        var outline = new PaperOutline([..Enumerable.Range(0, 40).SelectMany(index => new[] { EntryOf($"Section {index}", 2, index * 10 + 1), EntryOf($"Topic {index}", 4, index * 10 + 2) })], FileReadUnit.LINE, false);
        var description = DescriptionOf(outline);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(description["outline"]!.AsArray(), Has.Count.EqualTo(40).And.All.Matches<JsonNode>(entry => TitleOf(entry).StartsWith("Section ", StringComparison.Ordinal)));
            Assert.That(description["outline_has_more"], Is.Null, "All sections are there.");
        }
    }

    [Test]
    public void AnOutlineWhichIsStillTooLongIsCutAndSaysSo()
    {
        var manySections = DescriptionOf(new([..Enumerable.Range(1, 200).Select(index => EntryOf($"{index}", 2, index))], FileReadUnit.LINE, false));
        var longTitles = DescriptionOf(new([..Enumerable.Range(1, 50).Select(index => EntryOf(new string('x', 250), 2, index))], FileReadUnit.PAGE, false));
        var moreThanWasRead = DescriptionOf(new([EntryOf("1 Introduction", 1, 1)], FileReadUnit.PAGE, true));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(manySections["outline"]!.AsArray(), Has.Count.EqualTo(PaperOutline.MAX_ENTRIES));
            Assert.That(manySections["outline_has_more"]!.GetValue<bool>(), Is.True);
            Assert.That(longTitles["outline"]!.AsArray().Sum(entry => entry!.ToJsonString().Length), Is.LessThanOrEqualTo(PaperOutline.MAX_CHARACTERS).And.GreaterThan(PaperOutline.MAX_CHARACTERS - 400));
            Assert.That(moreThanWasRead["outline_has_more"]!.GetValue<bool>(), Is.True);
        }
    }

    [TestCase(5, 19, "1 Introduction")]
    [TestCase(23, 24, "2.1 Größen")]
    [TestCase(41, 50, "2.1.1 Annahmen", Description = "A heading of a paragraph names no section.")]
    [TestCase(5, 65, "1 Introduction – 3 Results")]
    [TestCase(1, 3, "Abstract")]
    [TestCase(1, 21, "Abstract – 2 Method")]
    public void APassageIsNamedByItsSections(int from, int to, string expectedSection) => Assert.That(PAPER.SectionOf(new FilePartRange(null, from, to)), Is.EqualTo(expectedSection));

    [Test]
    public void TextBeforeTheFirstHeadingHasNoSection()
    {
        var outline = new PaperOutline([EntryOf("1 Introduction", 2, 5)], FileReadUnit.LINE, false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outline.SectionOf(new FilePartRange(null, 1, 4)), Is.Null);
            Assert.That(outline.SectionOf(new FilePartRange(null, 1, 10)), Is.EqualTo("1 Introduction"));
            Assert.That(PaperOutline.NONE.SectionOf(new FilePartRange(null, 1, 10)), Is.Null);
        }
    }

    private static JsonObject DescriptionOf(PaperOutline outline)
    {
        var description = new JsonObject();
        outline.AddTo(description);
        return description;
    }

    private static string TitleOf(JsonNode? entry) => entry!["title"]!.GetValue<string>();

    private static string RangeOf(JsonNode? entry) => $"{entry!["from"]}-{entry["to"]}";

    private static FileOutlineEntry EntryOf(string title, int level, int? from) => new() { Title = title, Level = level, FirstUnit = from };
}