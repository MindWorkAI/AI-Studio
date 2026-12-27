using System.Diagnostics.CodeAnalysis;

using AIStudio.Tools.OpenXml;

using DocumentFormat.OpenXml;

using Markdig.Extensions.Footnotes;
using Markdig.Extensions.Mathematics;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax.Inlines;

using M = DocumentFormat.OpenXml.Math;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Converts what a block of Markdown holds within a line, such as bold text, code, and links, into a paragraph of a Word
/// document.
/// </summary>
/// <remarks>
/// Every text takes its look from the styles of the template; only what Markdown itself marks, such as bold text, is
/// formatted directly. A line break within a paragraph becomes a space, as with Pandoc, which writes a document without
/// a template. Only a formula on a line of its own keeps that line. A formula which has no Word formula stays LaTeX,
/// and a picture is replaced by its description.
/// </remarks>
/// <param name="styles">The styles of the template, e.g., of links and of code.</param>
/// <param name="formulas">The Word formulas of the text.</param>
/// <param name="linkIdOf">Adds the target of a link to the document and returns the ID of its relationship.</param>
internal sealed class MarkdownWordInlines(WordStyles styles, WordFormulas formulas, Func<Uri, string> linkIdOf)
{
    /// <summary>
    /// A space without any width, which keeps a formula in the text, see KeepLoneFormulaInText.
    /// </summary>
    private const string ZERO_WIDTH_SPACE = "\u200B";

    /// <summary>
    /// The kinds of link targets a reader of the document can follow. A link to a heading of the
    /// answer, for instance, leads nowhere in the document.
    /// </summary>
    private static readonly HashSet<string> LINK_SCHEMES = new(StringComparer.OrdinalIgnoreCase) { "http", "https", "mailto", "file", "ftp" };

    /// <summary>
    /// Converts what a block holds within its lines into a paragraph.
    /// </summary>
    /// <param name="inlines">What the block holds; null for an empty paragraph.</param>
    /// <param name="styleId">The ID of the paragraph style; null for the default style.</param>
    /// <returns>The paragraph.</returns>
    public W.Paragraph ParagraphOf(ContainerInline? inlines, string? styleId)
    {
        var paragraph = ParagraphWithStyle(styleId);
        if (inlines is not null)
            this.AppendInlines(paragraph, inlines, RunFormat.PLAIN);

        KeepLoneFormulaInText(paragraph);
        return paragraph;
    }

    /// <summary>
    /// Returns an empty paragraph with the given style.
    /// </summary>
    /// <param name="styleId">The ID of the paragraph style; null for the default style.</param>
    public static W.Paragraph ParagraphWithStyle(string? styleId) => styleId is null
        ? new W.Paragraph()
        : new W.Paragraph(new W.ParagraphProperties { ParagraphStyleId = new W.ParagraphStyleId { Val = styleId } });

    /// <summary>
    /// Moves a formula with which a paragraph starts from a line of its own into the text, so that it follows what
    /// stands before it, e.g., the number of a list item. On a line of its own, it would move to the middle.
    /// </summary>
    /// <param name="paragraph">The paragraph.</param>
    public static void KeepFirstFormulaInText(W.Paragraph paragraph)
    {
        if (paragraph.ChildElements.FirstOrDefault(child => child is not W.ParagraphProperties) is not M.Paragraph formula)
            return;

        foreach (var math in formula.Elements<M.OfficeMath>().ToList())
        {
            math.Remove();
            formula.InsertBeforeSelf(math);
        }

        formula.Remove();
        KeepLoneFormulaInText(paragraph);
    }

    /// <summary>
    /// Keeps a formula within the text when its paragraph holds nothing else, e.g., in a cell of a table: Word would
    /// move it to a line of its own, in the middle, whatever the alignment of the paragraph is.
    /// </summary>
    /// <param name="paragraph">The paragraph.</param>
    public static void KeepLoneFormulaInText(W.Paragraph paragraph)
    {
        if (paragraph.ChildElements.Where(child => child is not W.ParagraphProperties).ToList() is [M.OfficeMath])
            paragraph.Append(PlainRunOf(ZERO_WIDTH_SPACE));
    }

    /// <summary>
    /// Returns the raised number of a footnote, the way the chat shows it.
    /// </summary>
    /// <param name="number">The number of the footnote.</param>
    public static W.Run RaisedNumberOf(int number) => RunOf(number.ToString(), RunFormat.PLAIN with { Position = W.VerticalPositionValues.Superscript });

    /// <summary>
    /// Returns a run with a text which takes the look of its paragraph.
    /// </summary>
    /// <param name="text">The text.</param>
    public static W.Run PlainRunOf(string text) => RunOf(text, RunFormat.PLAIN);

    /// <summary>
    /// Appends what a block or an inline element holds to a paragraph or a link, in the given format.
    /// </summary>
    /// <remarks>
    /// Markdig nests the inline elements: a bold text holds its words, a link its text. The format collects what the
    /// elements around a text mark, so that its run carries all of it.
    /// </remarks>
    /// <param name="target">The paragraph or link which takes the runs.</param>
    /// <param name="inlines">The inline elements.</param>
    /// <param name="format">How the elements around them mark the text.</param>
    private void AppendInlines(OpenXmlCompositeElement target, ContainerInline inlines, RunFormat format)
    {
        foreach (var inline in inlines)
            switch (inline)
            {
                case LiteralInline literal:
                    AppendText(target, literal.Content.ToString(), format);
                    break;

                case HtmlEntityInline entity:
                    AppendText(target, entity.Transcoded.ToString(), format);
                    break;

                case CodeInline code:
                    AppendText(target, code.Content, format with { CharacterStyle = styles.InlineCode });
                    break;

                case MathInline math when formulas.TryGet(WordFormula.Of(math), out var wordFormula):
                    target.Append(WordFormula.Of(math).IsOnItsOwnLine ? new M.Paragraph(wordFormula) : wordFormula);
                    break;

                case MathInline math:
                    var delimiter = new string(math.Delimiter, math.DelimiterCount);
                    AppendText(target, $"{delimiter}{math.Content}{delimiter}", format);
                    break;

                // The box of an item of a task list; the text after it starts with a space:
                case TaskList task:
                    AppendText(target, task.Checked ? "☑" : "☐", format);
                    break;

                // Each footnote names its way back to the text, which a printed page cannot follow:
                case FootnoteLink { IsBackLink: true }:
                    break;

                case FootnoteLink footnoteLink:
                    AppendText(target, footnoteLink.Footnote.Order.ToString(), format with { Position = W.VerticalPositionValues.Superscript });
                    break;

                case LineBreakInline lineBreak when lineBreak.IsHard || this.IsLineOfFormula(lineBreak.PreviousSibling) || this.IsLineOfFormula(lineBreak.NextSibling):
                    target.Append(new W.Run(new W.Break()));
                    break;

                case LineBreakInline:
                    AppendText(target, " ", format);
                    break;

                case AutolinkInline autolink:
                    this.AppendLink(target, autolink.IsEmail ? $"mailto:{autolink.Url}" : autolink.Url, null, autolink.Url, format);
                    break;

                // A picture of the answer is a link to a file which the document cannot carry, so its description stands in for it:
                case LinkInline { IsImage: true } image:
                    this.AppendInlines(target, image, format);
                    break;

                case LinkInline link:
                    this.AppendLink(target, link.Url, link, link.Url ?? string.Empty, format);
                    break;

                case EmphasisInline emphasis:
                    this.AppendInlines(target, emphasis, FormatOf(emphasis, format));
                    break;

                case ContainerInline container:
                    this.AppendInlines(target, container, format);
                    break;
            }
    }

    /// <summary>
    /// Whether an inline element becomes a Word formula on a line of its own.
    /// </summary>
    private bool IsLineOfFormula(Inline? inline) => inline is MathInline math && WordFormula.Of(math) is { IsOnItsOwnLine: true } formula && formulas.Contains(formula);

    /// <summary>
    /// Appends a link, or only its text when the document cannot lead anywhere with it.
    /// </summary>
    /// <param name="target">The paragraph to append the link to.</param>
    /// <param name="url">Where the link leads.</param>
    /// <param name="text">The text of the link; null when the link shows its target.</param>
    /// <param name="fallbackText">What the link shows when it has no text.</param>
    /// <param name="format">The formatting around the link.</param>
    private void AppendLink(OpenXmlCompositeElement target, string? url, ContainerInline? text, string fallbackText, RunFormat format)
    {
        if (!TryReadLinkTarget(url, out var uri))
        {
            if (text is not null)
                this.AppendInlines(target, text, format);
            else
                AppendText(target, fallbackText, format);

            return;
        }

        var hyperlink = new W.Hyperlink { Id = linkIdOf(uri), History = true };
        var linkFormat = format with { CharacterStyle = styles.Hyperlink };
        if (text is not null)
            this.AppendInlines(hyperlink, text, linkFormat);

        if (!hyperlink.HasChildren)
            AppendText(hyperlink, fallbackText, linkFormat);

        target.Append(hyperlink);
    }

    /// <remarks>
    /// The scheme has to be written out: on Linux and macOS, .NET takes a path such as /docs for
    /// a file, which a link in an answer hardly ever means.
    /// </remarks>
    private static bool TryReadLinkTarget(string? url, [NotNullWhen(true)] out Uri? uri)
    {
        uri = null;
        return !string.IsNullOrWhiteSpace(url)
               && Uri.TryCreate(url, UriKind.Absolute, out uri)
               && LINK_SCHEMES.Contains(uri.Scheme)
               && url.StartsWith($"{uri.Scheme}:", StringComparison.OrdinalIgnoreCase);
    }

    private static RunFormat FormatOf(EmphasisInline emphasis, RunFormat format) => (emphasis.DelimiterChar, emphasis.DelimiterCount) switch
    {
        ('*' or '_', 1) => format with { Italic = true },
        ('*' or '_', _) => format with { Bold = true },
        ('~', 1) => format with { Position = W.VerticalPositionValues.Subscript },
        ('~', _) => format with { Strike = true },
        ('^', _) => format with { Position = W.VerticalPositionValues.Superscript },
        ('+', _) => format with { Underline = true },
        ('=', _) => format with { Highlight = true },

        _ => format,
    };

    private static void AppendText(OpenXmlCompositeElement target, string text, RunFormat format)
    {
        if (text.Length > 0)
            target.Append(RunOf(text, format));
    }

    private static W.Run RunOf(string text, RunFormat format)
    {
        var run = new W.Run();
        if (format != RunFormat.PLAIN)
            run.Append(new W.RunProperties
            {
                RunStyle = format.CharacterStyle is { } style ? new W.RunStyle { Val = style } : null,
                Bold = format.Bold ? new W.Bold() : null,
                Italic = format.Italic ? new W.Italic() : null,
                Strike = format.Strike ? new W.Strike() : null,
                Highlight = format.Highlight ? new W.Highlight { Val = W.HighlightColorValues.Yellow } : null,
                Underline = format.Underline ? new W.Underline { Val = W.UnderlineValues.Single } : null,
                VerticalTextAlignment = format.Position is { } position ? new W.VerticalTextAlignment { Val = position } : null,
            });

        run.Append(new W.Text(OpenXmlText.XmlSafe(text)) { Space = SpaceProcessingModeValues.Preserve });
        return run;
    }

    /// <summary>
    /// How Markdown marks a piece of text, which the runs of that text carry.
    /// </summary>
    /// <param name="CharacterStyle">The ID of a character style, e.g., of a link; null for none.</param>
    private sealed record RunFormat(
        bool Bold = false,
        bool Italic = false,
        bool Strike = false,
        bool Underline = false,
        bool Highlight = false,
        W.VerticalPositionValues? Position = null,
        string? CharacterStyle = null)
    {
        public static readonly RunFormat PLAIN = new();
    }
}