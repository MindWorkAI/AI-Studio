using Markdig;
using Markdig.Extensions.Mathematics;
using Markdig.Syntax;
using System.Text;
using System.Text.RegularExpressions;

namespace AIStudio.Tools;

public static partial class Markdown
{
    public static readonly MarkdownPipeline SAFE_MARKDOWN_PIPELINE = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .DisableHtml()
        .Build();

    public static readonly MarkdownPipeline CHAT_MARKDOWN_PIPELINE = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .UseSoftlineBreakAsHardlineBreak()
        .DisableHtml()
        .Build();

    /// <summary>
    /// The pipeline for text AI Studio read from somewhere else, such as a document or a passage of
    /// a data source: the safe pipeline without math.
    /// </summary>
    /// <remarks>
    /// Such text uses the dollar sign for prices, and a PDF puts it among the characters it could
    /// not read in a figure. Taken for math, it makes MudMarkdown typeset the whole page with
    /// MathJax, which replaces elements Blazor renders, so that the next render of them fails.
    /// </remarks>
    public static readonly MarkdownPipeline CONTENT_MARKDOWN_PIPELINE = CreateContentPipeline();

    private static MarkdownPipeline CreateContentPipeline()
    {
        var builder = new MarkdownPipelineBuilder().UseAdvancedExtensions().DisableHtml();
        builder.Extensions.TryRemove<MathExtension>();
        return builder.Build();
    }

    public static MudMarkdownProps DefaultConfig => new()
    {
        Heading =
        {
            OverrideTypo = typo => typo switch
            {
                Typo.h1 => Typo.h4,
                Typo.h2 => Typo.h5,
                Typo.h3 => Typo.h6,
                Typo.h4 => Typo.h6,
                Typo.h5 => Typo.h6,
                Typo.h6 => Typo.h6,
        
                _ => typo,
            },
        }
    };

    /// <summary>Escapes arbitrary text for literal display inside Markdown.</summary>
    public static string EscapeInlineText(string value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var escaped = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (character is '\r' or '\n' or '\t' || char.IsControl(character))
            {
                escaped.Append(' ');
                continue;
            }

            if (character is >= '!' and <= '/' or >= ':' and <= '@' or >= '[' and <= '`' or >= '{' and <= '~')
                escaped.Append('\\');

            escaped.Append(character);
        }

        return escaped.ToString();
    }

    /// <summary>Closes a code fence which the text opened but never closed.</summary>
    /// <remarks>
    /// An unclosed fence runs to the end of the document, so anything appended after it would be
    /// read as code instead of as Markdown. The chat never shows this, because it renders the answer
    /// and what belongs below it separately. A document is one text, and there an answer which ends
    /// in an open fence would swallow whatever follows it.
    /// </remarks>
    /// <param name="markdownText">The Markdown text to inspect.</param>
    /// <returns>The text with its open fence closed, or the text itself when no fence is open.</returns>
    public static string CloseOpenCodeFence(string markdownText)
    {
        if (string.IsNullOrWhiteSpace(markdownText))
            return markdownText;

        var document = Markdig.Markdown.Parse(markdownText, SAFE_MARKDOWN_PIPELINE);

        // Only the last fence of a text can be an open one: an open fence takes everything
        // after it with it, so no other block is able to follow it.
        if (document.Descendants<FencedCodeBlock>().LastOrDefault() is not { ClosingFencedCharCount: 0 } openFence)
            return markdownText;

        return $"{markdownText}\n{new string(openFence.FencedChar, openFence.OpeningFencedCharCount)}";
    }

    /// <summary>Puts a block of Markdown below a Markdown text, such as its sources or a notice.</summary>
    /// <param name="markdownText">The Markdown text.</param>
    /// <param name="block">The block to put below the text, or an empty string when there is none.</param>
    /// <returns>The text followed by the block.</returns>
    public static string AppendBlock(string markdownText, string block)
    {
        if (block.Length == 0)
            return markdownText;

        if (markdownText.Length == 0)
            return block;

        //
        // The blank line is not cosmetic: it ends a paragraph, a list, a table, or a block quote, so
        // that the block stands on its own instead of being pulled into the last block of the text.
        //
        return $"{CloseOpenCodeFence(markdownText)}\n\n{block}";
    }

    /// <summary>Joins every run of blank lines into one blank line, except inside code blocks.</summary>
    /// <remarks>
    /// A model often writes several blank lines after it thought or between its rounds of tool calls.
    /// The chat shows them as one, as Markdown does, but a text which leaves the app, through the
    /// clipboard, as a file, or sent to an assistant, would carry all of them. Inside a code block,
    /// every line belongs to the code, so its blank lines stay.
    /// </remarks>
    /// <param name="markdownText">The Markdown text.</param>
    /// <returns>The text with one blank line where it had several.</returns>
    public static string CollapseBlankLines(string markdownText)
    {
        if (string.IsNullOrEmpty(markdownText))
            return markdownText;

        var document = Markdig.Markdown.Parse(markdownText, SAFE_MARKDOWN_PIPELINE);
        var builder = new StringBuilder(markdownText.Length);
        var position = 0;

        // Code blocks never nest, so their spans follow each other in the order of the text:
        foreach (var codeBlock in document.Descendants<CodeBlock>())
        {
            var start = codeBlock.Span.Start;
            var end = Math.Min(codeBlock.Span.End + 1, markdownText.Length);
            if (start < position)
                continue;

            builder.Append(ManyBlankLines().Replace(markdownText[position..start], "\n\n"));
            builder.Append(markdownText, start, end - start);
            position = end;
        }

        builder.Append(ManyBlankLines().Replace(markdownText[position..], "\n\n"));
        return builder.ToString();
    }

    /// <summary>
    /// A line break followed by two or more blank lines, which may hold spaces, which read as one blank line.
    /// </summary>
    [GeneratedRegex(@"\n(?:[ \t\r]*\n){2,}")]
    private static partial Regex ManyBlankLines();

    public static string RemoveSharedIndentation(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        return RemoveSharedIndentation(value.AsSpan());
    }

    private static string RemoveSharedIndentation(ReadOnlySpan<char> value)
    {
        var firstContentLineStart = -1;
        var lastContentLineStart = -1;
        var lastContentLineEnd = -1;
        var commonIndentation = int.MaxValue;
        var position = 0;

        while (TryGetNextLine(value, position, out var lineStart, out var currentLineEnd, out var nextPosition))
        {
            var lineContent = value[lineStart..currentLineEnd];
            if (IsWhiteSpace(lineContent))
            {
                position = nextPosition;
                continue;
            }

            if (firstContentLineStart < 0)
                firstContentLineStart = lineStart;

            lastContentLineStart = lineStart;
            lastContentLineEnd = currentLineEnd;
            commonIndentation = Math.Min(commonIndentation, CountIndentation(lineContent));
            position = nextPosition;
        }

        if (firstContentLineStart < 0)
            return string.Empty;

        if (commonIndentation == int.MaxValue)
            commonIndentation = 0;

        var builder = new StringBuilder(lastContentLineEnd - firstContentLineStart);
        var shouldAppendLineBreak = false;
        position = firstContentLineStart;
        
        while (TryGetNextLine(value, position, out var lineStart, out var lineEnd, out var nextPosition))
        {
            var lineContent = value[lineStart..lineEnd];

            if (shouldAppendLineBreak)
                builder.Append('\n');

            if (IsWhiteSpace(lineContent))
                shouldAppendLineBreak = true;
            else if (lineContent.Length > commonIndentation)
            {
                builder.Append(lineContent[commonIndentation..]);
                shouldAppendLineBreak = true;
            }
            else
                shouldAppendLineBreak = true;

            if (lineStart == lastContentLineStart)
                break;

            position = nextPosition;
        }

        return builder.ToString();
    }

    private static bool IsWhiteSpace(ReadOnlySpan<char> value)
    {
        foreach (var character in value)
        {
            if (!char.IsWhiteSpace(character))
                return false;
        }

        return true;
    }

    private static int CountIndentation(ReadOnlySpan<char> value)
    {
        var indentation = 0;
        while (indentation < value.Length && char.IsWhiteSpace(value[indentation]))
            indentation++;

        return indentation;
    }

    private static bool TryGetNextLine(ReadOnlySpan<char> value, int position, out int lineStart, out int lineEnd, out int nextPosition)
    {
        if (position > value.Length)
        {
            lineStart = 0;
            lineEnd = 0;
            nextPosition = position;
            return false;
        }

        lineStart = position;
        for (var i = position; i < value.Length; i++)
        {
            if (value[i] != '\n')
                continue;

            lineEnd = i > lineStart && value[i - 1] == '\r'
                ? i - 1
                : i;

            nextPosition = i + 1;
            return true;
        }

        lineEnd = value.Length;
        nextPosition = value.Length + 1;
        return true;
    }
}