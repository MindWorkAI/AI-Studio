using AIStudio.Tools.TemplatePlaceholders;

namespace AIStudio.Tests.Tools.TemplatePlaceholders;

/// <summary>
/// Checks which texts hold markers of placeholders, and where.
/// </summary>
[TestFixture]
public sealed class PlaceholderMarkersTests
{
    [TestCase("{{date}}", 0, 8, "date")]
    [TestCase("Date: {{ meeting.date }}.", 6, 18, "meeting.date")]
    [TestCase("{{\tMeeting.Date }}", 0, 18, "Meeting.Date")]
    [TestCase("ä ß € é ø ş ł ж 日本 한 {{title}} 한", 21, 9, "title")]
    [TestCase("{ {{title}}", 2, 9, "title")]
    [TestCase("{{project.grantNumber2}}", 0, 24, "project.grantNumber2")]
    public void AMarkerIsFound(string text, int start, int length, string name)
    {
        var marker = PlaceholderMarkers.Find(text).Single();
        Assert.That(new[] { marker.Start.ToString(), marker.Length.ToString(), marker.Name }, Is.EqualTo(new[] { start.ToString(), length.ToString(), name }));
    }

    [TestCase("{{ }}")]
    [TestCase("{{}}")]
    [TestCase("{{a..b}}")]
    [TestCase("{{a.}}")]
    [TestCase("{{.a}}")]
    [TestCase("{{a_b}}")]
    [TestCase("{{a b}}")]
    [TestCase("{{1a}}")]
    [TestCase("{{date}")]
    [TestCase("{date}}")]
    [TestCase("{{{date}}}")]
    [TestCase("{{{{date}}")]
    [TestCase("{{date}}}")]
    [TestCase("{{datum€}}")]
    [TestCase("{{äpfel}}")]
    [TestCase("<date>")]
    [TestCase("")]
    public void ATextWithoutAValidMarkerHoldsNone(string text)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(PlaceholderMarkers.Find(text), Is.Empty);
            Assert.That(PlaceholderMarkers.HasAny(text), Is.False);
        }
    }

    [Test]
    public void SeveralMarkersAreFoundInTheirOrder()
    {
        var markers = PlaceholderMarkers.Find("Meeting on {{meeting.date}} from {{meeting.start}} to {{meeting.end}}{{meeting.location}}");
        Assert.That(markers.Select(marker => marker.Name), Is.EqualTo(new[] { "meeting.date", "meeting.start", "meeting.end", "meeting.location" }));
    }

    [Test]
    public void AMarkerOfAnUnknownNameIsFoundWithoutAPlaceholder()
    {
        var markers = PlaceholderMarkers.Find("{{meeting.dat}} {{Meeting.Date}}");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(markers.Select(marker => marker.Name), Is.EqualTo(new[] { "meeting.dat", "Meeting.Date" }));
            Assert.That(markers[0].Placeholder, Is.Null, "A typing error is found, so that a check can report it.");
            Assert.That(markers[1].Placeholder?.Name, Is.EqualTo("meeting.date"));
            Assert.That(PlaceholderMarkers.HasAny("{{meeting.dat}}"), Is.True);
        }
    }

    [Test]
    public void AMarkerEndsAfterItsLastBrace()
    {
        var marker = PlaceholderMarkers.Find("x{{date}}y").Single();
        Assert.That("x{{date}}y"[marker.Start..marker.End], Is.EqualTo("{{date}}"));
    }
}