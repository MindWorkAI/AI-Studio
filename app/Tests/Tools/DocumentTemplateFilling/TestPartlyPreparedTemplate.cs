using AIStudio.AIOperations.DocumentStructureAnalysis;
using AIStudio.Tests.Tools.Word;
using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.Word;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;

using W = DocumentFormat.OpenXml.Wordprocessing;

using static AIStudio.Tests.Tools.Word.TestWordFormTemplate;

namespace AIStudio.Tests.Tools.DocumentTemplateFilling;

/// <summary>
/// A letter whose only placeholder of AI Studio takes its date, while its recipient and its sample text, which the
/// content replaces, need the analysis.
/// </summary>
internal static class TestPartlyPreparedTemplate
{
    /// <summary>
    /// The paragraph with the placeholder, above the letter.
    /// </summary>
    public const string DATE_LINE = "Date: {{date}}";

    /// <summary>
    /// The ID of the region which takes the content, in place of the sample text of the letter.
    /// </summary>
    public const string LETTER_REGION = "R1";

    /// <summary>
    /// Creates the template: the test template with bookmarks, and the paragraph with the date above them.
    /// </summary>
    public static MemoryStream Create()
    {
        var stream = TestWordFormTemplate.Create(new TestWordFormTemplateOptions(Bookmarks: true));
        using (var document = WordprocessingDocument.Open(stream, true))
            document.MainDocumentPart!.Document!.Body!.InsertAt(new W.Paragraph(new W.Run(new W.Text(DATE_LINE) { Space = SpaceProcessingModeValues.Preserve })), 0);

        stream.Position = 0;
        return stream;
    }

    /// <summary>
    /// Returns what the template means: what an analysis of the rest could find, the recipient as a value and the
    /// sample text of the letter as a region, joined with the placeholder.
    /// </summary>
    /// <param name="outline">The outline of the template.</param>
    public static DocumentStructure StructureOf(WordTemplateOutline outline)
    {
        var placeholders = PlaceholderStructure.Of(outline).Structure!;
        return PlaceholderStructure.Merge(AnalysisOf(PlaceholderStructure.ForAnalysis(outline, placeholders)), placeholders, outline);
    }

    /// <summary>
    /// Returns what an analysis of the rest could find.
    /// </summary>
    /// <param name="forAnalysis">The outline as the analysis sees it, without the placeholder.</param>
    public static DocumentStructure AnalysisOf(WordTemplateOutline forAnalysis)
    {
        // The bookmark of the letter starts in the first of its two paragraphs:
        var letter = forAnalysis.Blocks.FindIndex(block => block.Id == forAnalysis.Slots.Single(slot => slot.Name == LETTER_BOOKMARK).Block);
        return new DocumentStructure
        {
            DocumentKind = "letter",
            Language = "en-US",
            Slots = forAnalysis.Slots.Select(slot => slot.Name == RECIPIENT_BOOKMARK
                ? new DocumentSlotMeaning { Id = slot.Id, Role = DocumentSlotRole.VALUE, Meaning = "the name of the recipient", ValueType = DocumentValueType.TEXT }
                : new DocumentSlotMeaning { Id = slot.Id, Role = DocumentSlotRole.FIXED }).ToList(),
            Regions =
            [
                new DocumentRegion
                {
                    Id = LETTER_REGION,
                    FirstBlock = forAnalysis.Blocks[letter].Id,
                    LastBlock = forAnalysis.Blocks[letter + 1].Id,
                    Kind = DocumentRegionKind.FLOW,
                    Meaning = "the text of the letter",
                },
            ],
        };
    }
}