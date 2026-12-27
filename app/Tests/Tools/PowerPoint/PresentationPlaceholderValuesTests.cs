using System.Globalization;

using AIStudio.Tools.PowerPoint;
using AIStudio.Tools.TemplatePlaceholders;

namespace AIStudio.Tests.Tools.PowerPoint;

/// <summary>
/// Checks the values of the placeholders of AI Studio which the model writes for a slide deck, and the texts the slides
/// show for them.
/// </summary>
[TestFixture]
public sealed class PresentationPlaceholderValuesTests
{
    private const string TEXT_BEYOND_ASCII = "ä ß € é ø ş ł ж 日本 한";

    private static readonly IReadOnlyList<TemplatePlaceholder> ASKED = new[] { "project.name", "date", "meeting.start", "meeting.participants", "sender.address", "total.net", "summary" }
        .Select(name => PlaceholderCatalog.TryFind(name, out var placeholder) ? placeholder : throw new InvalidOperationException(name))
        .ToList();

    [Test]
    public void ValuesWhichFitTheirPlaceholdersPass()
    {
        var issues = new List<string>();
        PresentationPlaceholderValues.Validate(new Dictionary<string, string>
        {
            ["project.name"] = TEXT_BEYOND_ASCII,
            ["Date"] = "2026-12-03",
            ["meeting.start"] = "9:30",
            ["meeting.participants"] = "Ada\nGrace",
            ["sender.address"] = "Example Street 1\n12345 Example City",
            ["total.net"] = "1,234.50 €",
            ["summary"] = string.Empty,
        }, ASKED, issues);

        Assert.That(issues, Is.Empty, "An empty value stands for one the source material does not give.");
    }

    [Test]
    public void ValuesWhichDoNotFitAreReportedForTheModel()
    {
        var issues = new List<string>();
        PresentationPlaceholderValues.Validate(new Dictionary<string, string>
        {
            ["projekt.name"] = "Mars",
            ["title"] = "Weekly",
            ["date"] = "December 3, 2026",
            ["DATE"] = "2026-12-03",
            ["meeting.start"] = "9.30 am",
            ["project.name"] = "Mars\nVenus",
        }, ASKED, issues);

        Assert.That(issues, Is.EqualTo(new[]
        {
            "\"placeholders\" names \"projekt.name\", which is no placeholder of PLACEHOLDERS. Leave it out.",
            "\"placeholders\" names \"title\", which is no placeholder of PLACEHOLDERS. Leave it out.",
            "The value of the placeholder \"date\" is no date. Write a date as YYYY-MM-DD, e.g., 2026-03-14, or \"\" when the source material gives none.",
            "\"placeholders\" names the placeholder \"date\" twice. Name each placeholder once.",
            "The value of the placeholder \"meeting.start\" is no time. Write a time as HH:mm, e.g., 09:30, or \"\" when the source material gives none.",
            "The value of the placeholder \"project.name\" has several lines, but it takes one. Write it in one line.",
        }));
    }

    [Test]
    public void DatesAndTimesAreWrittenInTheLanguageOfThePresentation()
    {
        var written = new Dictionary<string, string>
        {
            ["Project.Name"] = TEXT_BEYOND_ASCII,
            ["date"] = "2026-12-03",
            ["meeting.start"] = "09:30",
            ["meeting.participants"] = "Ada\nGrace",
        };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PresentationPlaceholderValues.Of(written, CultureInfo.GetCultureInfo("de-DE")), Is.EqualTo(new Dictionary<string, string>
            {
                ["project.name"] = TEXT_BEYOND_ASCII,
                ["date"] = "3. Dezember 2026",
                ["meeting.start"] = "09:30",
                ["meeting.participants"] = "Ada\nGrace",
            }), "The names follow the catalog, whatever their case.");

            var english = PresentationPlaceholderValues.Of(written, CultureInfo.GetCultureInfo("en-US"));
            Assert.That(english["date"], Is.EqualTo("December 3, 2026"));
            Assert.That(english["meeting.start"], Is.EqualTo(new TimeOnly(9, 30).ToString("t", CultureInfo.GetCultureInfo("en-US"))));
        }
    }

    [Test]
    public void AValueTheCheckRefusesNeverReachesASlide()
    {
        var shown = PresentationPlaceholderValues.Of(new Dictionary<string, string>
        {
            ["projekt.name"] = "Mars",
            ["date"] = "tomorrow",
            ["meeting.end"] = "25:00",
            ["version"] = "2\n3",
            ["subject"] = string.Empty,
            ["title"] = "Weekly",
            ["TITLE"] = "Monthly",
        }, CultureInfo.GetCultureInfo("de-DE"));

        Assert.That(shown, Is.EqualTo(new Dictionary<string, string> { ["title"] = "Weekly" }), "The first of two values for one placeholder counts, as the check asks for one.");
    }
}