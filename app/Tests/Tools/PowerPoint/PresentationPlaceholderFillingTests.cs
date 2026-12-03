using AIStudio.Tools.PowerPoint;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;

using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace AIStudio.Tests.Tools.PowerPoint;

/// <summary>
/// Checks how the placeholders of AI Studio in a PowerPoint template are filled, e.g., <c>{{project.name}}</c>.
/// </summary>
[TestFixture]
public sealed class PresentationPlaceholderFillingTests
{
    private static readonly SlotBounds FULL_TEXT = TestTemplate.MASTER_BODY_BOUNDS;
    private static readonly SlotBounds FOOTER = new(838_200, 6_356_350, 4_114_800, 365_125);
    private static readonly SlotBounds TOP_RIGHT = new(9_000_000, 100_000, 3_000_000, 300_000);
    private static readonly SlotBounds BOTTOM_RIGHT = new(9_000_000, 6_356_350, 3_000_000, 300_000);

    private const string TEXT_BEYOND_ASCII = "ä ß € é ø ş ł ж 日本 한";

    private static readonly Dictionary<string, string> VALUES = new()
    {
        ["project.name"] = "Mars",
        ["date"] = "December 3, 2026",
        ["version"] = "2",
        ["title"] = $"Weekly {TEXT_BEYOND_ASCII}",
        ["meeting.participants"] = "Ada\nGrace",
    };

    [Test]
    public void TheMasterTheLayoutsAndTheSlidesShowTheValues()
    {
        using var file = TestTemplate.Create(
            new TestTemplateOptions(Slides:
            [
                new TestSlide(0, (TestPlaceholder.Title(), "{{title}}"), (TestPlaceholder.Text(1, FULL_TEXT), "{{meeting.participants}}"))
                {
                    Elements = [TestElement.TextBox(TOP_RIGHT, "Participants: {{meeting.participants}}")],
                },
            ]) { MasterTextBoxes = [new TestTextBox(FOOTER, "{{project.name}} · {{ Date }}")] },
            new TestLayout("Content", TestPlaceholder.Title(), TestPlaceholder.Text(1, FULL_TEXT)) { TextBoxes = [new TestTextBox(BOTTOM_RIGHT, "Version {{version}}")] });

        using var document = PresentationDocument.Open(file, true);
        var unfilled = Fill(document, VALUES);
        var slide = document.PresentationPart!.SlideParts.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ShownTextsOf(MasterOf(document)), Is.EqualTo(new[] { "Mars · December 3, 2026" }));
            Assert.That(ShownTextsOf(LayoutOf(document)), Is.EqualTo(new[] { "Version 2" }));
            Assert.That(TextsOf(slide), Is.EqualTo(new[] { $"Weekly {TEXT_BEYOND_ASCII}", "Ada\nGrace", "Participants: Ada, Grace" }), "A list alone in its paragraph shows one entry per line, within a sentence separated by commas.");
            Assert.That(unfilled, Is.Empty);
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void AValueTakesTheLookOfTheRunWhereItsPlaceholderStarts()
    {
        using var file = TestTemplate.Create(
            new TestTemplateOptions(Slides: [new TestSlide(0, (TestPlaceholder.Title(), "News")) { Elements = [TestElement.TextBox(TOP_RIGHT, "split")] }]),
            new TestLayout("Content", TestPlaceholder.Title(), TestPlaceholder.Text(1, FULL_TEXT)));

        using var document = PresentationDocument.Open(file, true);
        var paragraph = document.PresentationPart!.SlideParts.Single().Slide!.Descendants<A.Paragraph>().Single(paragraph => paragraph.InnerText == "split");
        paragraph.RemoveAllChildren<A.Run>();
        paragraph.Append(
            new A.Run(new A.RunProperties { Bold = true }, new A.Text("{{proj")),
            new A.Run(new A.RunProperties { Italic = true }, new A.Text("ect.na")),
            new A.Run(new A.RunProperties { Italic = true }, new A.Text("me}} " + TEXT_BEYOND_ASCII)),
            new A.Run(new A.RunProperties { Italic = true }, new A.Text(" {{meeting.participants}}")));

        var unfilled = Fill(document, VALUES);
        var runs = paragraph.Elements<A.Run>().ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(runs.Select(run => run.Text?.Text), Is.EqualTo(new[] { "Mars", $" {TEXT_BEYOND_ASCII}", " ", "Ada, Grace" }));
            Assert.That(runs.Select(run => run.RunProperties?.Bold?.Value ?? false), Is.EqualTo(new[] { true, false, false, false }));
            Assert.That(runs.Select(run => run.RunProperties?.Italic?.Value ?? false), Is.EqualTo(new[] { false, true, true, true }));
            Assert.That(unfilled, Is.Empty);
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void TheLinesOfAValueBecomeLineBreaksInTheLookOfTheirRun()
    {
        using var file = TestTemplate.Create(
            new TestTemplateOptions(Slides: [new TestSlide(0, (TestPlaceholder.Title(), "News")) { Elements = [TestElement.TextBox(TOP_RIGHT, "{{sender.address}}")] }]),
            new TestLayout("Content", TestPlaceholder.Title(), TestPlaceholder.Text(1, FULL_TEXT)));

        using var document = PresentationDocument.Open(file, true);
        var paragraph = document.PresentationPart!.SlideParts.Single().Slide!.Descendants<A.Paragraph>().Single(paragraph => paragraph.InnerText == "{{sender.address}}");
        paragraph.Elements<A.Run>().Single().RunProperties = new A.RunProperties { FontSize = 1200 };

        var unfilled = Fill(document, new Dictionary<string, string> { ["sender.address"] = $"Example Street 1\n12345 {TEXT_BEYOND_ASCII}" });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(paragraph.ChildElements.Select(child => child.LocalName), Is.EqualTo(new[] { "r", "br", "r" }));
            Assert.That(paragraph.Elements<A.Run>().Select(run => run.Text?.Text), Is.EqualTo(new[] { "Example Street 1", $"12345 {TEXT_BEYOND_ASCII}" }));
            Assert.That(paragraph.Elements<A.Break>().Single().RunProperties?.FontSize?.Value, Is.EqualTo(1200), "The line break takes the look of the value.");
            Assert.That(unfilled, Is.Empty);
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void APlaceholderWithoutAValueGoesAndIsReportedOnce()
    {
        using var file = TestTemplate.Create(
            new TestTemplateOptions(Slides: [new TestSlide(0, (TestPlaceholder.Title(), "{{date}}"), (TestPlaceholder.Text(1, FULL_TEXT), "Version {{version}}"))])
            {
                MasterTextBoxes = [new TestTextBox(FOOTER, "{{project.name}} · {{date}}")],
            },
            new TestLayout("Content", TestPlaceholder.Title(), TestPlaceholder.Text(1, FULL_TEXT)));

        using var document = PresentationDocument.Open(file, true);
        var unfilled = Fill(document, new Dictionary<string, string> { ["project.name"] = "Mars", ["version"] = string.Empty });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ShownTextsOf(MasterOf(document)), Is.EqualTo(new[] { "Mars · " }), "A slide is shown rather than filled in, so the placeholder goes.");
            Assert.That(TextsOf(document.PresentationPart!.SlideParts.Single()), Is.EqualTo(new[] { string.Empty, "Version " }));
            Assert.That(unfilled, Is.EqualTo(new[] { "date", "version" }), "An empty value counts as none.");
            Assert.That(ValidationErrorsOf(document), Is.Empty);
        }
    }

    [Test]
    public void UnknownNamesPlaceholdersNoSlideTakesAndPromptTextsStay()
    {
        using var file = TestTemplate.Create(
            new TestTemplateOptions(Slides: [new TestSlide(0, (TestPlaceholder.Title(), "{{meeting.dat}} {{toc}} {{agendaItem.title}} {{title}}"))]),
            new TestLayout("Content", TestPlaceholder.Title() with { PromptText = "{{title}}" }, TestPlaceholder.Text(1, FULL_TEXT) with { PromptText = "{{minutes.decisions}}" }));

        using var document = PresentationDocument.Open(file, true);
        var unfilled = Fill(document, VALUES);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextsOf(document.PresentationPart!.SlideParts.Single()), Is.EqualTo(new[] { $"{{{{meeting.dat}}}} {{{{toc}}}} {{{{agendaItem.title}}}} Weekly {TEXT_BEYOND_ASCII}" }), "The check of the template reports them instead.");
            Assert.That(PromptTextsOf(LayoutOf(document)), Is.EqualTo(new[] { "{{title}}", "{{minutes.decisions}}" }), "No slide shows a prompt text.");
            Assert.That(unfilled, Is.Empty);
        }
    }

    [Test]
    public void AFooterTextShowsTheValues()
    {
        var unfilled = new List<string>();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(PresentationPlaceholderFilling.FillText("{{project.name}} · {{ DATE }}", VALUES, unfilled), Is.EqualTo("Mars · December 3, 2026"));
            Assert.That(PresentationPlaceholderFilling.FillText("{{meeting.participants}}", VALUES, unfilled), Is.EqualTo("Ada\nGrace"));
            Assert.That(PresentationPlaceholderFilling.FillText("With {{meeting.participants}}", VALUES, unfilled), Is.EqualTo("With Ada, Grace"));
            Assert.That(PresentationPlaceholderFilling.FillText("{{projekt.name}} {{toc}} {{client.name}}", VALUES, unfilled), Is.EqualTo("{{projekt.name}} {{toc}} "));
            Assert.That(PresentationPlaceholderFilling.FillText(TEXT_BEYOND_ASCII, VALUES, unfilled), Is.EqualTo(TEXT_BEYOND_ASCII));
            Assert.That(unfilled, Is.EqualTo(new[] { "client.name" }));
        }
    }

    private static List<string> Fill(PresentationDocument document, IReadOnlyDictionary<string, string> values)
    {
        var unfilled = new List<string>();
        var presentationPart = document.PresentationPart!;
        PresentationPlaceholderFilling.Fill(presentationPart, presentationPart.SlideParts, values, unfilled);
        return unfilled;
    }

    private static P.CommonSlideData MasterOf(PresentationDocument document) => document.PresentationPart!.SlideMasterParts.Single().SlideMaster!.CommonSlideData!;

    private static P.CommonSlideData LayoutOf(PresentationDocument document) => document.PresentationPart!.SlideMasterParts.Single().SlideLayoutParts.Single().SlideLayout!.CommonSlideData!;

    /// <summary>
    /// The texts of the shapes of a slide master or a slide layout which are no placeholders of PowerPoint, one per shape.
    /// </summary>
    private static List<string> ShownTextsOf(P.CommonSlideData commonSlideData) => commonSlideData.ShapeTree!.Elements<P.Shape>()
        .Where(shape => !shape.Descendants<P.PlaceholderShape>().Any())
        .Select(TextOf)
        .ToList();

    /// <summary>
    /// The prompt texts of the placeholders of PowerPoint on a slide master or a slide layout which hold one.
    /// </summary>
    private static List<string> PromptTextsOf(P.CommonSlideData commonSlideData) => commonSlideData.ShapeTree!.Elements<P.Shape>()
        .Where(shape => shape.Descendants<P.PlaceholderShape>().Any() && shape.TextBody is not null)
        .Select(TextOf)
        .Where(text => text.Length > 0)
        .ToList();

    /// <summary>
    /// The texts of all shapes of a slide, one per shape.
    /// </summary>
    private static List<string> TextsOf(SlidePart slide) => slide.Slide!.CommonSlideData!.ShapeTree!.Elements<P.Shape>()
        .Where(shape => shape.TextBody is not null)
        .Select(TextOf)
        .ToList();

    /// <summary>
    /// The text of a shape, with a line feed for a line break and between paragraphs.
    /// </summary>
    private static string TextOf(P.Shape shape) => string.Join('\n', shape.TextBody!.Elements<A.Paragraph>().Select(paragraph => string.Concat(paragraph.ChildElements.Select(child => child switch
    {
        A.Run run => run.Text?.Text ?? string.Empty,
        A.Break => "\n",
        _ => string.Empty,
    }))));

    private static List<string> ValidationErrorsOf(PresentationDocument document) => new OpenXmlValidator(FileFormatVersions.Office2019)
        .Validate(document)
        .Select(error => $"{error.Part?.Uri} {error.Path?.XPath}: {error.Description}")
        .ToList();
}