using AIStudio.Tools.Word;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tests.Tools.Word;

/// <summary>
/// Checks what goes from a Word document once its body was cleared or filled.
/// </summary>
[TestFixture]
public sealed class WordPackageCleanupTests
{
    [Test]
    public void ANoteCalledFromTheTextStaysAndCommentsGoWithTheirMarks()
    {
        using var stream = new MemoryStream();
        using var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document);
        var mainPart = document.AddMainDocumentPart();
        mainPart.Document = new W.Document(new W.Body(new W.Paragraph(
            new W.CommentRangeStart { Id = "0" },
            new W.Run(new W.Text("Text which stays, with a note.")),
            new W.Run(new W.RunProperties(new W.VerticalTextAlignment { Val = W.VerticalPositionValues.Superscript }), new W.FootnoteReference { Id = 1 }),
            new W.CommentRangeEnd { Id = "0" },
            new W.Run(new W.CommentReference { Id = "0" }))));

        mainPart.AddNewPart<FootnotesPart>().Footnotes = new W.Footnotes(
            new W.Footnote(new W.Paragraph(new W.Run(new W.SeparatorMark()))) { Type = W.FootnoteEndnoteValues.Separator, Id = -1 },
            new W.Footnote(new W.Paragraph(new W.Run(new W.Text("The note of the text which stays.")))) { Id = 1 },
            new W.Footnote(new W.Paragraph(new W.Run(new W.Text("A note of the removed sample text.")))) { Id = 2 });

        mainPart.AddNewPart<WordprocessingCommentsPart>().Comments = new W.Comments(new W.Comment(new W.Paragraph(new W.Run(new W.Text("Enter the date here.")))) { Id = "0", Author = "Template author" });

        WordPackageCleanup.RemoveWhatOnlyTheBodyUsed(mainPart);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mainPart.FootnotesPart!.Footnotes!.Elements<W.Footnote>().Select(note => note.Id?.Value), Is.EqualTo(new long?[] { -1, 1 }), "The separator and the note which the text calls stay.");
            Assert.That(mainPart.WordprocessingCommentsPart, Is.Null);
            Assert.That(mainPart.Document.Descendants().Where(element => element is W.CommentRangeStart or W.CommentRangeEnd or W.CommentReference), Is.Empty, "Marks of comments without their part would make Word offer a repair.");
            Assert.That(mainPart.Document.Body!.InnerText, Is.EqualTo("Text which stays, with a note."));
            Assert.That(new OpenXmlValidator(FileFormatVersions.Office2019).Validate(document).Select(error => error.Description), Is.Empty);
        }
    }
}