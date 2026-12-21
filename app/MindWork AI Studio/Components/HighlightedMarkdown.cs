using AIStudio.Tools.CodeHighlighting;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace AIStudio.Components;

/// <summary>
/// Renders Markdown the way MudMarkdown does, highlights the code blocks of more languages than the
/// library does, such as Python or SQL, and puts a header above every code block.
/// </summary>
/// <remarks>
/// MudBlazor.Markdown highlights only a few languages itself, and its highlighter is internal.
/// MudMarkdown renders every code block through RenderCodeBlock, though, and lets us override that.
/// A block in one of the languages of CodeHighlighters becomes a HighlightedCodeBlock; any other block
/// stays as the library renders it. A block which names no language gets the one its code is written in,
/// see CodeLanguageDetector, the same as when it is saved as a file. Above either, CodeBlockHeader names
/// the language and holds the buttons of the block, so the copy button of the library stays off.
/// </remarks>
public class HighlightedMarkdown : MudMarkdown
{
    /// <summary>
    /// The text of a code block: its lines, each with the line break it came with.
    /// </summary>
    /// <param name="code">The code block, as Markdig read it.</param>
    /// <returns>The text of the block.</returns>
    internal static string TextOf(Markdig.Syntax.CodeBlock code) => code.Lines.ToString();

    /// <summary>
    /// The buttons a code block shows in its header before the copy button, such as one which saves
    /// it as a file.
    /// </summary>
    /// <param name="code">The code block, as Markdig read it.</param>
    /// <returns>The buttons, or null for none.</returns>
    protected virtual RenderFragment? GetCodeBlockActions(Markdig.Syntax.CodeBlock code) => null;

    #region Overrides of MudMarkdown

    /// <inheritdoc />
    protected override void RenderCodeBlock(in RenderTreeBuilder builder, ref int elementIndex, in Markdig.Syntax.CodeBlock code, in string? info, Typo typo)
    {
        var text = TextOf(code);
        var language = CodeLanguageDetector.FenceLanguageOf(info, text);

        //
        // Our frames are numbered by their place in this method, as Blazor asks for. The frames of
        // the library keep the running count it hands through every render method instead:
        //
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", "markdown-code-block");

        builder.OpenComponent<CodeBlockHeader>(2);
        builder.AddComponentParameter(3, nameof(CodeBlockHeader.Label), CodeBlockHeader.LabelOf(language));
        builder.AddComponentParameter(4, nameof(CodeBlockHeader.Text), text);
        builder.AddComponentParameter(5, nameof(CodeBlockHeader.Actions), this.GetCodeBlockActions(code));
        builder.CloseComponent();

        if (CodeHighlighters.TryGetRules(language, out _))
        {
            builder.OpenComponent<HighlightedCodeBlock>(6);
            builder.AddComponentParameter(7, nameof(HighlightedCodeBlock.Code), text);
            builder.AddComponentParameter(8, nameof(HighlightedCodeBlock.Language), language);
            builder.AddComponentParameter(9, nameof(HighlightedCodeBlock.Typo), typo);
            builder.CloseComponent();
        }
        else
        {
            this.Styling.CodeBlock.CopyButton = MudBlazor.CodeBlockCopyButton.None;
            base.RenderCodeBlock(builder, ref elementIndex, code, language, typo);
        }

        builder.CloseElement();
    }

    #endregion
}