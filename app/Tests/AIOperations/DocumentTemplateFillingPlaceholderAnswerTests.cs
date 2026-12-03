using System.Globalization;
using System.Text.Json;

using AIStudio.AIOperations.DocumentTemplateFilling;
using AIStudio.Chat;
using AIStudio.Tests.Tools.Word;
using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.TemplatePlaceholders;
using AIStudio.Tools.Word;

using DocumentFormat.OpenXml.Packaging;

using static AIStudio.Tests.Tools.Word.TestWordFormTemplate;

namespace AIStudio.Tests.AIOperations;

/// <summary>
/// Checks how AI Studio reads the answer of a model which fills a template prepared with placeholders, and what the
/// model learns about such a template.
/// </summary>
[TestFixture]
public sealed class DocumentTemplateFillingPlaceholderAnswerTests
{
    private static readonly CultureInfo US_ENGLISH = CultureInfo.GetCultureInfo("en-US");
    private static readonly DateOnly TODAY = new(2026, 12, 3);
    private static readonly string[] CONTENT = ["## Plan", "The team agreed on the plan.", "Here are your minutes:"];

    [Test]
    public void AValueGoesIntoEverySlotOfItsPlaceholder()
    {
        var request = Request();
        var result = DocumentTemplateFillingChecker.Check(Answer(), request);

        Assert.That(result.IsAnswered, Is.True, result.Reason);
        var plan = result.Plan!;
        var date = request.Structure.Placeholders.Single(placeholder => placeholder.Name == "meeting.date");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(date.SlotIds.Select(id => plan.Slots[id].Text), Has.All.EqualTo(WordDates.LongDateOf(TODAY, US_ENGLISH)));
            Assert.That(plan.Slots[SlotOf(request, "meeting.start")].Text, Is.EqualTo(new TimeOnly(9, 5).ToString("t", US_ENGLISH)), "A time is written in the language of the template.");
            Assert.That(plan.Slots[SlotOf(request, "meeting.participants")].Text, Is.EqualTo("Ms. Example\nMr. Sample"), "A list keeps one entry per line, without empty ones.");
            Assert.That(plan.Slots[SlotOf(request, "content")].Blocks, Is.EqualTo(new[] { WordBlockReference.OfContent(0), WordBlockReference.OfContent(1) }));
            Assert.That(plan.Unfilled, Is.EquivalentTo(request.Structure.Placeholders.Where(placeholder => placeholder.Name is "meeting.end" or "meeting.nextDate" or "minutes.number").SelectMany(placeholder => placeholder.SlotIds)));
            Assert.That(plan.Generated, Is.EqualTo(new[] { SlotOf(request, "toc") }), "AI Studio makes the table of contents itself.");
        }
    }

    [TestCaseSource(nameof(UnfitAnswers))]
    public void AnAnswerWhichDoesNotFitIsNoAnswer(Action<DocumentTemplateFillingAnswer> change, string expectedReason)
    {
        var answer = Answer();
        change(answer);

        var result = DocumentTemplateFillingChecker.Check(answer, Request());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsAnswered, Is.False);
            Assert.That(result.Reason, Does.Contain(expectedReason));
        }
    }

    [Test]
    public void ThePromptNamesThePlaceholdersWithTheMeaningsOfTheCatalog()
    {
        var request = Request();
        var prompt = DocumentTemplateFillingOperation.PromptOf(request);
        var json = JsonSerializer.Serialize(prompt, DocumentTemplateFillingOperation.PROMPT_OPTIONS);
        PlaceholderCatalog.TryFind("meeting.date", out var date);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(prompt.Slots.Select(slot => slot.Id), Is.EqualTo(new[] { "meeting.date", "meeting.start", "meeting.end", "meeting.participants", "content", "meeting.nextDate", "minutes.number" }), "The table of contents is no slot of the model.");
            Assert.That(prompt.Slots[0].Meaning, Is.EqualTo(date!.Description));
            Assert.That(prompt.Slots.Select(slot => slot.Sample ?? slot.Hint ?? string.Empty), Has.All.Empty);
            Assert.That(prompt.Slots.Select(slot => slot.Labels), Has.All.Null);
            Assert.That(prompt.Regions, Is.Empty);
            Assert.That(prompt.DocumentKind, Is.EqualTo("minutes"));
            Assert.That(json, Does.Not.Contain(MEETING_TEXT.Trim()).And.Not.Contain("{{").And.Not.Contain(NEXT_MEETING_LABEL), "No text of the template reaches the model.");
        }
    }

    private static IEnumerable<TestCaseData> UnfitAnswers()
    {
        yield return Case("a name the catalog does not know", answer => answer.Values!.Add(new FilledSlotAnswer { Slot = "meeting.dat", Value = "x" }), "no slot of the template to fill");
        yield return Case("the table of contents", answer => answer.Values!.Add(new FilledSlotAnswer { Slot = "toc", Value = "x" }), "no slot of the template to fill");
        yield return Case("a time of another form", answer => answer.Values![1].Value = "9:05 am", "not of the form HH:mm");
        yield return Case("a placeholder twice", answer => answer.Values!.Add(new FilledSlotAnswer { Slot = "Meeting.Date", Value = "2026-12-04" }), "the slot meeting.date twice");
        yield return Case("a region", answer => answer.Regions!.Add(new FilledRegionAnswer { Region = "R1", Blocks = [] }), "no region of the template to fill");
        yield return Case("a field of a row as a value", answer => answer.Values!.Add(new FilledSlotAnswer { Slot = "agendaItem.title", Value = "x" }), "no slot of the template to fill");
    }

    private static TestCaseData Case(string name, Action<DocumentTemplateFillingAnswer> change, string expectedReason) => new TestCaseData(change, expectedReason).SetArgDisplayNames(name);

    private static DocumentTemplateFillingAnswer Answer() => new()
    {
        Values =
        [
            new FilledSlotAnswer { Slot = "Meeting.Date", Value = "2026-12-03" },
            new FilledSlotAnswer { Slot = "meeting.start", Value = "9:05" },
            new FilledSlotAnswer { Slot = "meeting.participants", Value = "Ms. Example\n\n Mr. Sample " },
            new FilledSlotAnswer { Slot = "content", Blocks = ["C1", "C2"] },
        ],
        Regions = [],
        Omitted = [new OmittedBlockAnswer { Block = "C3", Reason = "REMARK_TO_USER" }],
    };

    private static string SlotOf(DocumentTemplateFillingRequest request, string name) => request.Structure.Placeholders.Single(placeholder => placeholder.Name == name).SlotIds.Single();

    private static DocumentTemplateFillingRequest Request()
    {
        using var stream = Create(new TestWordFormTemplateOptions(Placeholders: true));
        using var document = WordprocessingDocument.Open(stream, false);
        var outline = WordTemplateOutlineReader.Read(document).Outline;
        return new DocumentTemplateFillingRequest(outline, PlaceholderStructure.Of(outline).Structure!, CONTENT, TODAY, US_ENGLISH, ChatRestrictions.NONE, true);
    }
}