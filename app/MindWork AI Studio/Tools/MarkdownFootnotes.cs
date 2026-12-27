using System.Globalization;

using Markdig.Extensions.Footnotes;
using Markdig.Parsers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace AIStudio.Tools;

/// <summary>
/// Shows the footnotes of a Markdown text, which MudMarkdown leaves out: a raised number in the text, and the notes below a
/// line at its end, each with its number, the same as in a Word document.
/// </summary>
/// <remarks>
/// A note has no jump back to the text, and its number none to the note: a chat shows many messages at once, whose notes
/// would share their anchors.<br/>
/// <br/>
/// Markdig drops a note which nothing in the text refers to. That may be the only place where an answer names its source,
/// and it happens to every note once a formula of its own stands between it and its number, since the chat shows the text
/// before and after such a formula on its own. So these notes stay in the text as the model wrote them.
/// </remarks>
internal static class MarkdownFootnotes
{
    /// <summary>
    /// Turns the footnotes of a parsed text into blocks and inlines which MudMarkdown knows.
    /// </summary>
    /// <param name="document">The parsed text.</param>
    public static void Show(MarkdownDocument document)
    {
        var groups = document.OfType<FootnoteGroup>().ToList();
        var unused = document.Descendants<FootnoteLinkReferenceDefinition>().Select(definition => definition.Footnote).Where(footnote => footnote.Parent is null).ToList();
        foreach (var group in groups)
            document.Remove(group);

        // Markdig sorts the notes together with the unused ones, which mixes up their order:
        var notes = groups.SelectMany(group => group.OfType<Footnote>()).OrderBy(footnote => footnote.Order).ToList();
        if (notes.Count > 0)
            document.Add(new ThematicBreakBlock(ThematicBreakParser.Default));

        foreach (var note in notes)
            MoveToEnd(document, note, RaisedNumber(note.Order.ToString(CultureInfo.InvariantCulture)));

        foreach (var note in unused)
            MoveToEnd(document, note, new LiteralInline($"[{note.Label}]:"));

        foreach (var link in document.Descendants<FootnoteLink>().ToList())
            ShowNumber(link);
    }

    /// <summary>
    /// Moves the blocks of a note to the end of the text, behind the mark which names the note.
    /// </summary>
    private static void MoveToEnd(MarkdownDocument document, Footnote note, Inline mark)
    {
        // Markdig puts the ways back to the text into the last paragraph, or into one of their own:
        foreach (var wayBack in note.Descendants<FootnoteLink>().Where(link => link.IsBackLink).ToList())
            wayBack.Remove();

        if (note is [.., ParagraphBlock { Inline.FirstChild: null } emptied])
            note.Remove(emptied);

        // A note may start with a list or a code block, which cannot take the mark:
        if (note is not [ParagraphBlock { Inline: not null }, ..])
            note.Insert(0, new ParagraphBlock { Inline = new ContainerInline() });

        var inlines = ((ParagraphBlock)note[0]).Inline!;
        if (inlines.FirstChild is { } first)
        {
            first.InsertBefore(mark);
            mark.InsertAfter(new LiteralInline(" "));
        }
        else
            inlines.AppendChild(mark);

        note.TransferChildrenTo(document);
    }

    private static void ShowNumber(FootnoteLink link)
    {
        // Two notes at the same place, 1 and 2, must not read as 12:
        var number = link.Footnote.Order.ToString(CultureInfo.InvariantCulture);
        link.ReplaceBy(RaisedNumber(link.PreviousSibling is HtmlInline ? $", {number}" : number));
    }

    /// <summary>
    /// The only HTML in a text which AI Studio shows, since it is made of numbers alone. MudMarkdown has no other way to raise
    /// a text.
    /// </summary>
    private static HtmlInline RaisedNumber(string number) => new($"<sup>{number}</sup>");
}