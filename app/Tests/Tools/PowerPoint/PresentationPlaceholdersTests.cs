using AIStudio.Tools.PowerPoint;
using AIStudio.Tools.TemplatePlaceholders;

using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace AIStudio.Tests.Tools.PowerPoint;

/// <summary>
/// Checks how the placeholders of AI Studio in a PowerPoint template are read, e.g., <c>{{project.name}}</c>.
/// </summary>
[TestFixture]
public sealed class PresentationPlaceholdersTests
{
    private static readonly SlotBounds FULL_TEXT = TestTemplate.MASTER_BODY_BOUNDS;
    private static readonly SlotBounds LEFT_TEXT = new(838_200, 1_825_625, 5_150_000, 4_351_338);
    private static readonly SlotBounds RIGHT_TEXT = new(6_200_000, 1_825_625, 5_150_000, 4_351_338);
    private static readonly SlotBounds RIGHT_PICTURE = new(6_200_000, 1_825_625, 5_150_000, 3_500_000);
    private static readonly SlotBounds LABEL_ABOVE_TEXT = new(838_200, 1_400_000, 3_000_000, 300_000);
    private static readonly SlotBounds FOOTER = new(838_200, 6_356_350, 4_114_800, 365_125);
    private static readonly SlotBounds TOP_RIGHT = new(9_000_000, 100_000, 3_000_000, 300_000);

    [Test]
    public void TheTextBoxesOfTheMasterAndOfALayoutHoldPlaceholdersForEverySlide()
    {
        var template = Read(
            new TestTemplateOptions { MasterTextBoxes = [new TestTextBox(FOOTER, "{{project.name}} · {{ Date }}")] },
            new TestLayout("Content", TestPlaceholder.Title(), TestPlaceholder.Text(1, FULL_TEXT)) { TextBoxes = [new TestTextBox(TOP_RIGHT, "Version {{version}}")] });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(template.Placeholders.Select(found => found.Placeholder.Name), Is.EqualTo(new[] { "project.name", "date", "version" }));
            Assert.That(template.Placeholders.Select(found => found.Place), Is.EqualTo(new[] { PlaceholderPlace.MASTER, PlaceholderPlace.MASTER, PlaceholderPlace.LAYOUT }));
            Assert.That(template.Placeholders[2].PartUri, Is.EqualTo(template.Families[0].Variants[0].Layout.PartUri));
            Assert.That(template.PlaceholderIssues, Is.Empty);
        }
    }

    [Test]
    public void ASlotWhosePromptTextIsOnePlaceholderIsMeantForIt()
    {
        var template = Read(
            new TestTemplateOptions(),
            new TestLayout("Decisions", TestPlaceholder.Title(), TestPlaceholder.Text(1, FULL_TEXT) with { PromptText = " {{ Minutes.Decisions }} " }));

        var text = template.Families[0].Slots.Single(slot => slot.Role is PlaceholderRole.TEXT);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text.Meaning?.Name, Is.EqualTo("minutes.decisions"));
            Assert.That(template.Families[0].Slots.Single(slot => slot.Role is PlaceholderRole.TITLE).Meaning, Is.Null);
            Assert.That(template.ToCatalogPrompt(), Does.Contain("text 1 (full width, middle, up to ").And.Contain(", for the decisions which the meeting took)"));
            Assert.That(template.Placeholders, Is.Empty, "No slide shows the prompt text of a layout.");
            Assert.That(template.PlaceholderIssues, Is.Empty);
        }
    }

    [Test]
    public void PromptTextsWhichNoSlotCanTakeAreReported()
    {
        var template = Read(
            new TestTemplateOptions(),
            new TestLayout(
                "Agenda ä ß € é ø ş ł ж 日本 한",
                TestPlaceholder.Title(),
                TestPlaceholder.Text(1, LEFT_TEXT) with { PromptText = "Decisions: {{minutes.decisions}}" },
                TestPlaceholder.Text(2, RIGHT_TEXT) with { PromptText = "{{agendaItem.title}}" },
                TestPlaceholder.Label(3, LABEL_ABOVE_TEXT) with { PromptText = "{{minutes.decison}}" },
                TestPlaceholder.Picture(4, RIGHT_PICTURE) with { PromptText = "{{title}}" },
                TestPlaceholder.Footer(5, FOOTER) with { PromptText = "{{project.name}}" }));

        const string LAYOUT = "Agenda ä ß € é ø ş ł ж 日本 한";
        using (Assert.EnterMultipleScope())
        {
            Assert.That(template.PlaceholderIssues, Is.EqualTo(new[]
            {
                new PlaceholderIssue(PlaceholderIssueKind.NOT_ALONE, "minutes.decisions", PlaceholderPlace.LAYOUT, null, LAYOUT),
                new PlaceholderIssue(PlaceholderIssueKind.NOT_SUPPORTED, "agendaItem.title", PlaceholderPlace.LAYOUT, null, LAYOUT),
                new PlaceholderIssue(PlaceholderIssueKind.UNKNOWN_NAME, "minutes.decison", PlaceholderPlace.LAYOUT, null, LAYOUT),
                new PlaceholderIssue(PlaceholderIssueKind.NOT_SUPPORTED, "title", PlaceholderPlace.LAYOUT, null, LAYOUT),
                new PlaceholderIssue(PlaceholderIssueKind.NOT_SUPPORTED, "project.name", PlaceholderPlace.LAYOUT, null, LAYOUT),
            }));

            Assert.That(template.Families[0].Slots.Select(slot => slot.Meaning), Has.All.Null);
            Assert.That(template.Placeholders, Is.Empty);
        }
    }

    [Test]
    public void TheSlidesOfTheTemplateHoldPlaceholdersInAllTheirTexts()
    {
        var template = Read(
            new TestTemplateOptions(Slides:
            [
                new TestSlide(0, (TestPlaceholder.Title(), "{{title}}"), (TestPlaceholder.Text(1, FULL_TEXT), "ä ß € é ø ş ł ж 日本 한 {{subject}}"))
                {
                    Elements = [TestElement.TextBox(TOP_RIGHT, "{{toc}} {{chapter.title}} {{agendaItem.title}} {{meeting.dat}}")],
                },
            ]),
            new TestLayout("Content", TestPlaceholder.Title(), TestPlaceholder.Text(1, FULL_TEXT)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(template.Placeholders.Select(found => found.Placeholder.Name), Is.EqualTo(new[] { "title", "subject" }));
            Assert.That(template.Placeholders.Select(found => found.Place), Has.All.EqualTo(PlaceholderPlace.SLIDE));
            Assert.That(template.Placeholders.Select(found => found.PartUri), Has.All.EqualTo(template.Slides[0].PartUri));
            Assert.That(template.PlaceholderIssues, Is.EqualTo(new[]
            {
                new PlaceholderIssue(PlaceholderIssueKind.NOT_SUPPORTED, "toc", PlaceholderPlace.SLIDE, 1),
                new PlaceholderIssue(PlaceholderIssueKind.NOT_SUPPORTED, "chapter.title", PlaceholderPlace.SLIDE, 1),
                new PlaceholderIssue(PlaceholderIssueKind.NOT_SUPPORTED, "agendaItem.title", PlaceholderPlace.SLIDE, 1),
                new PlaceholderIssue(PlaceholderIssueKind.UNKNOWN_NAME, "meeting.dat", PlaceholderPlace.SLIDE, 1),
            }));
        }
    }

    [Test]
    public void TextsWhichLookLikePlaceholdersAreReported()
    {
        const string LAYOUT = "Agenda ä ß € é ø ş ł ж 日本 한";
        var template = Read(
            new TestTemplateOptions(Slides: [new TestSlide(0, (TestPlaceholder.Title(), "{{meeting_title}} {{title}}"), (TestPlaceholder.Text(1, FULL_TEXT), "Agenda {{…}}"))])
            {
                MasterTextBoxes = [new TestTextBox(FOOTER, "{{project-name}} · {{date}}")],
            },
            new TestLayout(LAYOUT, TestPlaceholder.Title(), TestPlaceholder.Text(1, FULL_TEXT) with { PromptText = "{{minutes decisions}}" }));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(template.PlaceholderIssues, Is.EquivalentTo(new[]
            {
                new PlaceholderIssue(PlaceholderIssueKind.LOOKS_LIKE_A_PLACEHOLDER, "project-name", PlaceholderPlace.MASTER),
                new PlaceholderIssue(PlaceholderIssueKind.LOOKS_LIKE_A_PLACEHOLDER, "minutes decisions", PlaceholderPlace.LAYOUT, null, LAYOUT),
                new PlaceholderIssue(PlaceholderIssueKind.LOOKS_LIKE_A_PLACEHOLDER, "meeting_title", PlaceholderPlace.SLIDE, 1),
            }));

            Assert.That(template.Placeholders.Select(found => found.Placeholder.Name), Is.EqualTo(new[] { "date", "title" }), "The placeholders next to them take their values.");
            Assert.That(template.Families[0].Slots.Select(slot => slot.Meaning), Has.All.Null);
        }
    }

    [Test]
    public void APlaceholderCountsAcrossRunsButNotAcrossALineBreakOrInAField()
    {
        var slide = new P.Slide(new P.CommonSlideData(new P.ShapeTree(new P.Shape(new P.TextBody(
            new A.BodyProperties(),
            new A.Paragraph(new A.Run(new A.Text("{{proj")), new A.Run(new A.Text("ect.na")), new A.Run(new A.Text("me}} ä ß € é ø ş ł ж 日本 한"))),
            new A.Paragraph(new A.Run(new A.Text("{{meeting.")), new A.Break(), new A.Run(new A.Text("date}}"))),
            new A.Paragraph(new A.Field(new A.Text("{{title}}")) { Id = "{0B2C3D4E-5F60-4718-92A3-B4C5D6E7F809}", Type = "slidenum" }))))));

        var placeholders = new PresentationPlaceholders();
        placeholders.VisitSlide(slide, new Uri("/ppt/slides/slide3.xml", UriKind.Relative), 3);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(placeholders.Placeholders.Select(found => found.Placeholder.Name), Is.EqualTo(new[] { "project.name" }));
            Assert.That(placeholders.Issues, Is.EqualTo(new[]
            {
                new PlaceholderIssue(PlaceholderIssueKind.NOT_PLAIN_TEXT, "meeting.date", PlaceholderPlace.SLIDE, 3),
                new PlaceholderIssue(PlaceholderIssueKind.NOT_PLAIN_TEXT, "title", PlaceholderPlace.SLIDE, 3),
            }));
        }
    }

    [Test]
    public void APromptTextOfTheMasterTakesNoPlaceholder()
    {
        var placeholders = new PresentationPlaceholders();
        var textBody = new P.TextBody(new A.BodyProperties(), new A.ListStyle(), new A.Paragraph(new A.Run(new A.Text("{{date}}"))), new A.Paragraph());
        var meaning = placeholders.ReadPromptText(PresentationPlaceholders.PromptTextOf(textBody), false, PlaceholderPlace.MASTER, string.Empty);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(PresentationPlaceholders.PromptTextOf(textBody), Is.EqualTo("{{date}}\n"));
            Assert.That(meaning, Is.Null);
            Assert.That(placeholders.Issues, Is.EqualTo(new[] { new PlaceholderIssue(PlaceholderIssueKind.NOT_SUPPORTED, "date", PlaceholderPlace.MASTER) }));
        }
    }

    [Test]
    public void ATemplateWithoutPlaceholdersHasNone()
    {
        var template = Read(new TestTemplateOptions(), new TestLayout("Content", TestPlaceholder.Title(), TestPlaceholder.Text(1, FULL_TEXT) with { PromptText = "Click to add text" }));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(template.Placeholders, Is.Empty);
            Assert.That(template.PlaceholderIssues, Is.Empty);
            Assert.That(template.Families[0].Slots.Select(slot => slot.Meaning), Has.All.Null);
        }
    }

    [Test]
    public void TheModelIsAskedForThePlaceholdersOfTheMasterTheLayoutsTheChosenSlidesAndTheFooter()
    {
        var template = Read(
            new TestTemplateOptions(Slides:
            [
                new TestSlide(0, (TestPlaceholder.Title(), "{{title}}")),
                new TestSlide(0, (TestPlaceholder.Title(), "{{subject}} {{date}}")),
            ]) { MasterTextBoxes = [new TestTextBox(FOOTER, "{{project.name}}")] },
            new TestLayout("Content", TestPlaceholder.Title(), TestPlaceholder.Text(1, FULL_TEXT)) { TextBoxes = [new TestTextBox(TOP_RIGHT, "{{version}} {{date}}")] });

        var placeholders = template.PlaceholdersFor([TemplateSlideUse.OMIT, TemplateSlideUse.KEEP], "{{classification}} · {{Project.Name}} {{toc}} {{agendaItem.title}} {{projekt.name}}");
        Assert.That(placeholders.Select(placeholder => placeholder.Name), Is.EqualTo(new[] { "project.name", "version", "date", "subject", "classification" }), "Each placeholder once; a slide the user left out, and what a slide cannot take, do not count.");
    }

    private static PresentationTemplate Read(TestTemplateOptions options, params TestLayout[] layouts)
    {
        using var stream = TestTemplate.Create(options, layouts);
        return PresentationTemplate.Read(stream);
    }
}