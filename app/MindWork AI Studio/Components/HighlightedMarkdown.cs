using AIStudio.Chat;
using AIStudio.Tools.CodeHighlighting;
using AIStudio.Tools.Mail;

using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace AIStudio.Components;

/// <summary>
/// Renders Markdown the way MudMarkdown does, highlights the code blocks of more languages than the
/// library does, such as Python or SQL, shows the formulas of a chat which MathJax typesets, and asks
/// before it opens a link of a mail. It also shows what MudMarkdown leaves out without a word, such as
/// a table or a quote inside a list.
/// </summary>
/// <remarks>
/// What MudMarkdown leaves out within a line, such as the box of a task, is the job of
/// MarkdownDisplayExtension.<br/>
/// <br/>
/// MudBlazor.Markdown highlights only a few languages itself, and its highlighter is internal.
/// MudMarkdown renders every code block through RenderCodeBlock, though, and lets us override that.
/// A block in one of the languages of CodeHighlighters becomes a HighlightedCodeBlock; any other block
/// stays as the library renders it. A block which names no language gets the one its code is written in,
/// see CodeLanguageDetector, the same as when it is saved as a file.
/// </remarks>
public class HighlightedMarkdown : MudMarkdown
{
    /// <summary>
    /// The text of a code block: its lines, each with the line break it came with.
    /// </summary>
    /// <param name="code">The code block, as Markdig read it.</param>
    /// <returns>The text of the block.</returns>
    internal static string TextOf(Markdig.Syntax.CodeBlock code) => code.Lines.ToString();

    #region Overrides of MudMarkdown

    /// <inheritdoc />
    protected override void RenderCodeBlock(in RenderTreeBuilder builder, ref int elementIndex, in Markdig.Syntax.CodeBlock code, in string? info, Typo typo)
    {
        var text = TextOf(code);
        var language = CodeLanguageDetector.FenceLanguageOf(info, text);
        if (!CodeHighlighters.TryGetRules(language, out _))
        {
            //
            // The copy button of the library confirms in the language of the app, as ours does:
            //
            this.Styling.CodeBlock.CopyButtonText = CodeBlockCopyButton.ConfirmationText;
            base.RenderCodeBlock(builder, ref elementIndex, code, language, typo);
            return;
        }

        //
        // Our frames are numbered by their place in this method, as Blazor asks for. The frames of
        // the library keep the running count it hands through every render method instead:
        //
        builder.OpenComponent<HighlightedCodeBlock>(0);
        builder.AddComponentParameter(1, nameof(HighlightedCodeBlock.Code), text);
        builder.AddComponentParameter(2, nameof(HighlightedCodeBlock.Language), language);
        builder.AddComponentParameter(3, nameof(HighlightedCodeBlock.Typo), typo);
        builder.CloseComponent();
    }

    /// <inheritdoc />
    protected override void OnRenderInlinesDefault(RenderTreeBuilder builder, ref int elementIndex, Inline inline)
    {
        switch (inline)
        {
            case MathJaxFormulaInline formula:
                builder.OpenComponent<MathJaxInline>(0);
                builder.AddComponentParameter(1, nameof(MathJaxInline.Formula), formula.Formula);
                builder.AddComponentParameter(2, nameof(MathJaxInline.IsDisplayed), formula.IsDisplayed);
                builder.CloseComponent();
                break;

            case MailLinkInline link:
                builder.OpenComponent<ConfirmedLink>(3);
                builder.AddComponentParameter(4, nameof(ConfirmedLink.Target), link.Target);
                builder.AddComponentParameter(5, nameof(ConfirmedLink.ChildContent), (RenderFragment)(contentBuilder =>
                {
                    var contentIndex = 0;
                    this.RenderInlines(contentBuilder, ref contentIndex, link);
                }));
                builder.CloseComponent();
                break;

            default:
                base.OnRenderInlinesDefault(builder, ref elementIndex, inline);
                break;
        }
    }

    /// <summary>
    /// Renders the blocks of a list item which the library leaves out there, such as a table or a quote.
    /// </summary>
    protected override void OnRenderListDefault(RenderTreeBuilder builder, ref int elementIndex, Markdig.Syntax.Block block, Typo typo)
    {
        switch (block)
        {
            case Table table:
                this.RenderTable(builder, ref elementIndex, table);
                break;

            case QuoteBlock quote:
                builder.OpenElement(0, "blockquote");
                this.RenderMarkdown(builder, ref elementIndex, quote);
                builder.CloseElement();
                break;

            case HeadingBlock heading:
                var headingTypo = (Typo)heading.Level;
                this.RenderParagraphBlock(builder, ref elementIndex, heading, this.Props.Heading.OverrideTypo?.Invoke(headingTypo) ?? headingTypo);
                break;

            case ThematicBreakBlock:
                builder.OpenComponent<MudDivider>(1);
                builder.CloseComponent();
                break;

            default:
                this.OnRenderMarkdownBlockDefault(builder, ref elementIndex, block);
                break;
        }
    }

    /// <summary>
    /// Renders at least the content of a block which the library does not know, instead of leaving it out.
    /// </summary>
    protected override void OnRenderMarkdownBlockDefault(RenderTreeBuilder builder, ref int elementIndex, Markdig.Syntax.Block block)
    {
        switch (block)
        {
            case ContainerBlock container:
                this.RenderMarkdown(builder, ref elementIndex, container);
                break;

            case LeafBlock { Inline: not null } leaf:
                this.RenderParagraphBlock(builder, ref elementIndex, leaf, this.Props.Body.OverrideTypo ?? Typo.body1);
                break;
        }
    }

    /// <summary>
    /// Renders a row of a table with everything in its cells. The library shows only the first paragraph of a cell, but a
    /// cell of a table drawn with lines may hold a list as well.
    /// </summary>
    protected override void RenderTableRow(RenderTreeBuilder builder, ref int elementIndex, TableRow row, string cellElementName, int? minWidth = null)
    {
        builder.OpenElement(0, "tr");
        foreach (var cell in row.OfType<TableCell>())
        {
            builder.OpenElement(1, cellElementName);
            if (minWidth is > 0)
                builder.AddAttribute(2, "style", $"min-width:{minWidth}px");

            this.RenderMarkdown(builder, ref elementIndex, cell);
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    #endregion
}