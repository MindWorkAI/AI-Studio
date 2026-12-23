using Markdig;
using Markdig.Parsers.Inlines;
using Markdig.Renderers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace AIStudio.Tools;

/// <summary>
/// Reads the HTML tag "&lt;br&gt;" as a line break, although AI Studio reads any other HTML of a text as text.
/// </summary>
/// <remarks>
/// A row of a Markdown table is one line, so the tag is the only way to write a line break into a cell, and models use it
/// all the time. It loads nothing and runs nothing.<br/>
/// <br/>
/// The export through Pandoc reads the text without Markdig and follows the same rule, see PandocExportFilter.
/// </remarks>
public sealed class LineBreakTagExtension : IMarkdownExtension
{
    /// <inheritdoc />
    public void Setup(MarkdownPipelineBuilder pipeline)
    {
        if (!pipeline.InlineParsers.Contains<LineBreakTagParser>())
            pipeline.InlineParsers.InsertBefore<AutolinkInlineParser>(new LineBreakTagParser());

        // Setting up the same builder twice must not replace the tags twice:
        pipeline.DocumentProcessed -= ReplaceTags;
        pipeline.DocumentProcessed += ReplaceTags;
    }

    /// <inheritdoc />
    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    /// <remarks>
    /// Only now, with the whole document read: until then, Markdig takes a line break for the end of a row of a table.
    /// </remarks>
    private static void ReplaceTags(MarkdownDocument document)
    {
        foreach (var tag in document.Descendants<LineBreakTagInline>().ToList())
        {
            // The white space around the tag would start the next line, and the end of the line behind it would be a second line break:
            if (tag.PreviousSibling is LiteralInline before)
                before.Content.TrimEnd();

            if (tag.NextSibling is LiteralInline after)
                after.Content.TrimStart();
            else if (tag.NextSibling is LineBreakInline endOfLine)
                endOfLine.Remove();

            tag.ReplaceBy(new LineBreakInline { IsHard = true, Span = tag.Span, Line = tag.Line, Column = tag.Column });
        }
    }
}