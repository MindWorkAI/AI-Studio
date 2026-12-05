using System.Globalization;
using System.Text.Json;

using AIStudio.AIOperations;
using AIStudio.AIOperations.DocumentTemplateFilling;
using AIStudio.Chat;
using AIStudio.Settings;
using AIStudio.Tests.Tools.DocumentTemplateFilling;
using AIStudio.Tests.Tools.Word;
using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.TemplatePlaceholders;
using AIStudio.Tools.Word;

using DocumentFormat.OpenXml.Packaging;

using Microsoft.Extensions.Logging.Abstractions;

using static AIStudio.Tests.Tools.Word.TestWordFormTemplate;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tests.AIOperations;

/// <summary>
/// Checks how AI Studio reads the answer of a model which fills a template with placeholders, also one whose other
/// places the analysis found, and what the model learns about such a template.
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

    [Test]
    public void EntriesFillTheRowOfTheirCollection()
    {
        var request = Request();
        var result = DocumentTemplateFillingChecker.Check(AgendaAnswer(), request);

        Assert.That(result.IsAnswered, Is.True, result.Reason);
        var collection = result.Plan!.Collections.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(collection.Row, Is.EqualTo(2));
            Assert.That(collection.Block, Is.EqualTo(request.Outline.Blocks.FindIndex(block => block.Kind is WordBlockKind.TABLE)));
            Assert.That(collection.Entries, Has.Count.EqualTo(2), "An entry without anything in it goes.");
            Assert.That(collection.Entries[0]["agendaItem.title"].Text, Is.EqualTo("Budget"));
            Assert.That(collection.Entries[0]["agendaItem.content"].Blocks, Is.EqualTo(new[] { WordBlockReference.OfContent(0) }));
            Assert.That(collection.Entries[0]["agendaItem.actions"].Text, Is.EqualTo("Ms. Example sends the plan"));
            Assert.That(collection.Entries[1].ContainsKey("agendaItem.actions"), Is.False, "A field the entry leaves out stays empty.");
            Assert.That(collection.Entries[1]["agendaItem.content"].Blocks, Is.EqualTo(new[] { WordBlockReference.OfContent(1) }));
        }
    }

    [Test]
    public async Task ATemplateWhoseOnlyPlaceholdersAreTheFieldsOfARowReachesTheModel()
    {
        var request = RowsOnlyRequest();
        var prompt = DocumentTemplateFillingOperation.PromptOf(request);
        var operation = new DocumentTemplateFillingOperation(NullLogger<DocumentTemplateFillingOperation>.Instance, new SettingsManager(NullLogger<SettingsManager>.Instance, null!));

        var result = await operation.RunAsync(request, new AIOperationContext(AIStudio.Settings.Provider.NONE));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(prompt.Slots, Is.Empty);
            Assert.That(prompt.Regions, Is.Empty);
            Assert.That(prompt.Collections!.Single().Id, Is.EqualTo("agendaItem"));
            Assert.That(result.IsAnswered, Is.False, "No provider answers in a test.");
            Assert.That(result.Reason, Is.EqualTo("The AI did not return a response."), "AI Studio asks the model for the entries of the rows, as it asks for the values of slots.");
        }
    }

    [Test]
    public void RowsWithoutAPlaceForBlocksMayHoldTheContentWhileThePlanKeepsWhatTheyLeaveOut()
    {
        var answer = new DocumentTemplateFillingAnswer
        {
            Values = [],
            Regions = [],
            Collections = [new FilledCollectionAnswer { Collection = "agendaItem", Entries = [new FilledEntryAnswer { Values = [new FilledSlotAnswer { Slot = "agendaItem.title", Value = "Plan" }] }] }],
            Omitted =
            [
                new OmittedBlockAnswer { Block = "C1", Reason = "IN_SLOT" },
                new OmittedBlockAnswer { Block = "C2", Reason = "REPEATS_CONTENT" },
                new OmittedBlockAnswer { Block = "C3", Reason = "REMARK_TO_USER" },
            ],
        };

        var result = DocumentTemplateFillingChecker.Check(answer, RowsOnlyRequest());

        Assert.That(result.IsAnswered, Is.True, result.Reason);
        Assert.That(result.Plan!.Omitted, Is.EqualTo(new[] { 0, 1, 2 }), "No field of the rows takes blocks, so the export tells the user what the document lacks.");
    }

    [Test]
    public void RowsBehindTheBlocksOfTheOutlineStillTakeTheirEntries()
    {
        var request = RowsOnlyRequest(WordTemplateOutlineReader.MAX_BLOCKS);
        var answer = new DocumentTemplateFillingAnswer
        {
            Values = [],
            Regions = [],
            Collections = [new FilledCollectionAnswer { Collection = "agendaItem", Entries = [new FilledEntryAnswer { Values = [new FilledSlotAnswer { Slot = "agendaItem.title", Value = "Plan" }] }] }],
            Omitted = [new OmittedBlockAnswer { Block = "C1", Reason = "IN_SLOT" }, new OmittedBlockAnswer { Block = "C2", Reason = "REPEATS_CONTENT" }, new OmittedBlockAnswer { Block = "C3", Reason = "REMARK_TO_USER" }],
        };

        var result = DocumentTemplateFillingChecker.Check(answer, request);

        Assert.That(result.IsAnswered, Is.True, result.Reason);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(request.Outline.OmittedBlocks, Is.GreaterThan(0), "The outline lists only the beginning of the body.");
            Assert.That(result.Plan!.Collections.Single().Block, Is.EqualTo(WordTemplateOutlineReader.MAX_BLOCKS), "The plan names the table where the body holds it.");
        }
    }

    [TestCaseSource(nameof(UnfitAgendas))]
    public void AnAgendaWhichDoesNotFitIsNoAnswer(Action<DocumentTemplateFillingAnswer> change, string expectedReason)
    {
        var answer = AgendaAnswer();
        change(answer);

        var result = DocumentTemplateFillingChecker.Check(answer, Request());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsAnswered, Is.False);
            Assert.That(result.Reason, Does.Contain(expectedReason));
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

    [Test]
    public void ThePromptOfAPartlyPreparedTemplateHasThePlaceholdersTheSlotsAndTheRegions()
    {
        var request = PartlyPreparedRequest();
        var prompt = DocumentTemplateFillingOperation.PromptOf(request);
        var json = JsonSerializer.Serialize(prompt, DocumentTemplateFillingOperation.PROMPT_OPTIONS);
        var recipient = request.Outline.Slots.Single(slot => slot.Name == RECIPIENT_BOOKMARK).Id;
        PlaceholderCatalog.TryFind("date", out var date);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(prompt.Slots.Select(slot => slot.Id), Is.EqualTo(new[] { "date", recipient }), "The placeholders go by their names, the slots of the analysis by their IDs.");
            Assert.That(prompt.Slots[0].Meaning, Is.EqualTo(date!.Description));
            Assert.That(prompt.Slots[0].Labels, Is.Null, "No text of the template around a placeholder reaches the model.");
            Assert.That(prompt.Slots[1].Sample, Is.EqualTo(SAMPLE_RECIPIENT), "A slot of the analysis comes with what the outline tells about it.");
            Assert.That(prompt.Regions.Select(region => region.Id), Is.EqualTo(new[] { TestPartlyPreparedTemplate.LETTER_REGION }));
            Assert.That(prompt.Collections, Is.Null);
            Assert.That(json, Does.Not.Contain("{{"));
        }
    }

    [Test]
    public void AnAnswerFillsThePlaceholdersByNameAndTheRestByIdAtOnce()
    {
        var request = PartlyPreparedRequest();
        var recipient = request.Outline.Slots.Single(slot => slot.Name == RECIPIENT_BOOKMARK).Id;
        var result = DocumentTemplateFillingChecker.Check(PartlyPreparedAnswer(recipient), request);

        Assert.That(result.IsAnswered, Is.True, result.Reason);
        var plan = result.Plan!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.Slots[SlotOf(request, "date")].Text, Is.EqualTo(WordDates.LongDateOf(TODAY, US_ENGLISH)));
            Assert.That(plan.Slots[recipient].Text, Is.EqualTo("Ms. Example"));
            Assert.That(plan.Regions[TestPartlyPreparedTemplate.LETTER_REGION].Blocks, Is.EqualTo(new[] { WordBlockReference.OfContent(0), WordBlockReference.OfContent(1) }));
            Assert.That(plan.Unfilled, Does.Not.Contain(SlotOf(request, "date")).And.Not.Contain(recipient));
        }
    }

    [TestCaseSource(nameof(UnfitPartlyPreparedAnswers))]
    public void AnAnswerWhichDoesNotFitAPartlyPreparedTemplateIsNoAnswer(Action<DocumentTemplateFillingAnswer, DocumentTemplateFillingRequest> change, string expectedReason)
    {
        var request = PartlyPreparedRequest();
        var answer = PartlyPreparedAnswer(request.Outline.Slots.Single(slot => slot.Name == RECIPIENT_BOOKMARK).Id);
        change(answer, request);

        var result = DocumentTemplateFillingChecker.Check(answer, request);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsAnswered, Is.False);
            Assert.That(result.Reason, Does.Contain(expectedReason));
        }
    }

    private static IEnumerable<TestCaseData> UnfitPartlyPreparedAnswers()
    {
        yield return PartlyPreparedCase("the ID of a slot in other letters", (answer, _) => answer.Values![1].Slot = answer.Values[1].Slot!.ToLowerInvariant(), "no slot of the template to fill");
        yield return PartlyPreparedCase("a placeholder by the ID of its slot", (answer, request) => answer.Values![0].Slot = SlotOf(request, "date"), "no slot of the template to fill");
        yield return PartlyPreparedCase("no word about the region", (answer, _) => answer.Regions = [], $"said nothing about the region {TestPartlyPreparedTemplate.LETTER_REGION}");
    }

    private static TestCaseData PartlyPreparedCase(string name, Action<DocumentTemplateFillingAnswer, DocumentTemplateFillingRequest> change, string expectedReason) => new TestCaseData(change, expectedReason).SetArgDisplayNames(name);

    /// <summary>
    /// An answer to the partly prepared letter: the date by the name of its placeholder, the recipient by the ID of its
    /// slot, and the content in place of the sample text.
    /// </summary>
    private static DocumentTemplateFillingAnswer PartlyPreparedAnswer(string recipient) => new()
    {
        Values =
        [
            new FilledSlotAnswer { Slot = "Date", Value = "2026-12-03" },
            new FilledSlotAnswer { Slot = recipient, Value = "Ms. Example" },
        ],
        Regions = [new FilledRegionAnswer { Region = TestPartlyPreparedTemplate.LETTER_REGION, Blocks = ["C1", "C2"] }],
        Omitted = [new OmittedBlockAnswer { Block = "C3", Reason = "REMARK_TO_USER" }],
    };

    private static DocumentTemplateFillingRequest PartlyPreparedRequest()
    {
        using var stream = TestPartlyPreparedTemplate.Create();
        using var document = WordprocessingDocument.Open(stream, false);
        var outline = WordTemplateOutlineReader.Read(document).Outline;
        return new DocumentTemplateFillingRequest(outline, TestPartlyPreparedTemplate.StructureOf(outline), CONTENT, TODAY, US_ENGLISH, ChatRestrictions.NONE, true);
    }

    private static IEnumerable<TestCaseData> UnfitAnswers()
    {
        yield return Case("a name the catalog does not know", answer => answer.Values!.Add(new FilledSlotAnswer { Slot = "meeting.dat", Value = "x" }), "no slot of the template to fill");
        yield return Case("the table of contents", answer => answer.Values!.Add(new FilledSlotAnswer { Slot = "toc", Value = "x" }), "no slot of the template to fill");
        yield return Case("a time of another form", answer => answer.Values![1].Value = "9:05 am", "not of the form HH:mm");
        yield return Case("a placeholder twice", answer => answer.Values!.Add(new FilledSlotAnswer { Slot = "Meeting.Date", Value = "2026-12-04" }), "the slot meeting.date twice");
        yield return Case("a region", answer => answer.Regions!.Add(new FilledRegionAnswer { Region = "R1", Blocks = [] }), "no region of the template to fill");
        yield return Case("a field of a row as a value", answer => answer.Values!.Add(new FilledSlotAnswer { Slot = "agendaItem.title", Value = "x" }), "no slot of the template to fill");
        yield return Case("the content left out", answer =>
        {
            answer.Values![3].Blocks = [];
            answer.Omitted!.Add(new OmittedBlockAnswer { Block = "C1", Reason = "IN_SLOT" });
            answer.Omitted.Add(new OmittedBlockAnswer { Block = "C2", Reason = "REPEATS_CONTENT" });
        }, "put no block of the content where the template takes blocks");
    }

    private static IEnumerable<TestCaseData> UnfitAgendas()
    {
        yield return Case("no word about the collection", answer => answer.Collections = null, "said nothing about the collection agendaItem");
        yield return Case("an unknown collection", answer => answer.Collections![0]!.Collection = "actionItem", "no collection of the template");
        yield return Case("the collection twice", answer => answer.Collections!.Add(new FilledCollectionAnswer { Collection = "agendaItem", Entries = [] }), "the collection agendaItem twice");
        yield return Case("a field of another collection", answer => answer.Collections![0]!.Entries![0]!.Values!.Add(new FilledSlotAnswer { Slot = "actionItem.task", Value = "x" }), "which is no field of it");
        yield return Case("a field twice in an entry", answer => answer.Collections![0]!.Entries![0]!.Values!.Add(new FilledSlotAnswer { Slot = "AgendaItem.Title", Value = "x" }), "twice in one entry");
        yield return Case("a text for blocks", answer => answer.Collections![0]!.Entries![1]!.Values![1]!.Value = "x", "takes blocks of the content instead");
        yield return Case("blocks in another order", answer =>
        {
            answer.Collections![0]!.Entries![0]!.Values![1]!.Blocks = ["C2"];
            answer.Collections[0]!.Entries![1]!.Values![1]!.Blocks = ["C1"];
        }, "in another order than the content has");
        yield return Case("a block in an entry and left out", answer => answer.Collections![0]!.Entries![1]!.Values![1]!.Blocks = ["C2", "C3"], "for the list of blocks left out and for the collection agendaItem");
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
        Collections = [new FilledCollectionAnswer { Collection = "agendaItem", Entries = [] }],
        Omitted = [new OmittedBlockAnswer { Block = "C3", Reason = "REMARK_TO_USER" }],
    };

    /// <summary>
    /// An answer which puts the content into two agenda items, the first with a task, the second without one.
    /// </summary>
    private static DocumentTemplateFillingAnswer AgendaAnswer() => new()
    {
        Values = [new FilledSlotAnswer { Slot = "meeting.date", Value = "2026-12-03" }],
        Regions = [],
        Collections =
        [
            new FilledCollectionAnswer
            {
                Collection = "AgendaItem",
                Entries =
                [
                    new FilledEntryAnswer { Values = [new FilledSlotAnswer { Slot = "agendaItem.title", Value = "Budget" }, new FilledSlotAnswer { Slot = "agendaItem.content", Blocks = ["C1"] }, new FilledSlotAnswer { Slot = "agendaItem.actions", Value = "Ms. Example sends the plan" }] },
                    new FilledEntryAnswer { Values = [new FilledSlotAnswer { Slot = "agendaItem.title", Value = "Rollout" }, new FilledSlotAnswer { Slot = "agendaItem.content", Blocks = ["C2"] }] },
                    new FilledEntryAnswer { Values = [] },
                ],
            },
        ],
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

    /// <summary>
    /// Returns the request for a template whose only placeholders are the fields of a row which repeats for each agenda
    /// item, e.g., a list of topics without any further value.
    /// </summary>
    /// <param name="paragraphsBefore">How many paragraphs of sample text stand before the table.</param>
    private static DocumentTemplateFillingRequest RowsOnlyRequest(int paragraphsBefore = 0)
    {
        using var stream = Create();
        using (var template = WordprocessingDocument.Open(stream, true))
        {
            var body = template.MainDocumentPart!.Document!.Body!;
            body.InsertAt(new W.Table(
                new W.TableGrid(new W.GridColumn { Width = "6000" }, new W.GridColumn { Width = "3355" }),
                new W.TableRow(CellOf("{{agendaItem.title}}"), CellOf("{{agendaItem.actions}}"))), 0);

            for (var number = paragraphsBefore; number > 0; number--)
                body.InsertAt(new W.Paragraph(new W.Run(new W.Text($"Sample paragraph {number}."))), 0);
        }

        stream.Position = 0;
        using var document = WordprocessingDocument.Open(stream, false);
        var outline = WordTemplateOutlineReader.Read(document).Outline;
        return new DocumentTemplateFillingRequest(outline, PlaceholderStructure.Of(outline).Structure!, CONTENT, TODAY, US_ENGLISH, ChatRestrictions.NONE, true);
    }

    private static W.TableCell CellOf(string text) => new(new W.Paragraph(new W.Run(new W.Text(text))));
}