using AIStudio.Tools.TemplatePlaceholders;

namespace AIStudio.Tests.Tools.TemplatePlaceholders;

/// <summary>
/// Checks the words with which a check of a template tells its author where a placeholder lies which AI Studio cannot
/// fill, and why.
/// </summary>
[TestFixture]
public sealed class PlaceholderIssueTextsTests
{
    [Test]
    public void EveryKindOfIssueHasAReasonOfItsOwn()
    {
        var reasons = Enum.GetValues<PlaceholderIssueKind>().Select(kind => kind.Description).ToList();
        Assert.That(reasons, Is.Unique.And.None.Empty);
    }

    [Test]
    public void EveryPlaceHasADescriptionOfItsOwn()
    {
        var places = Enum.GetValues<PlaceholderPlace>().Select(place => new PlaceholderIssue(PlaceholderIssueKind.UNKNOWN_NAME, "meeting.dat", place).PlaceDescription).ToList();
        Assert.That(places, Is.Unique.And.None.Empty);
    }

    [TestCase(PlaceholderPlace.TABLE_ROW, 2, null, "Table, row 2")]
    [TestCase(PlaceholderPlace.SLIDE, 3, null, "Slide 3")]
    [TestCase(PlaceholderPlace.LAYOUT, null, "Agenda ä ß € é ø ş ł ж 日本 한", "Slide layout 'Agenda ä ß € é ø ş ł ж 日本 한'")]
    [TestCase(PlaceholderPlace.LAYOUT, null, null, "Slide layout")]
    [TestCase(PlaceholderPlace.SLIDE, null, null, "Slide")]
    public void APlaceNamesItsNumberOrItsName(PlaceholderPlace place, int? number, string? name, string expected)
    {
        Assert.That(new PlaceholderIssue(PlaceholderIssueKind.NOT_SUPPORTED, "toc", place, number, name).PlaceDescription, Is.EqualTo(expected));
    }
}