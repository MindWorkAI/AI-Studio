using AIStudio.Chat;
using AIStudio.Tools.Mail;
using Markdig;
using Markdig.Extensions.Abbreviations;
using Markdig.Extensions.Alerts;
using Markdig.Extensions.Citations;
using Markdig.Extensions.CustomContainers;
using Markdig.Extensions.DefinitionLists;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Extensions.Figures;
using Markdig.Extensions.Footers;
using Markdig.Extensions.GenericAttributes;
using Markdig.Extensions.Mathematics;
using Markdig.Syntax;
using System.Text;

namespace AIStudio.Tools;

public static class Markdown
{
    /// <summary>
    /// The pipeline for any Markdown text AI Studio shows, unless one of the others fits better.
    /// </summary>
    /// <remarks>
    /// Every pipeline for showing a text carries the MarkdownDisplayExtension, which keeps the text from loading images
    /// from the web. MarkdownPipelineTests checks that no component shows a text with any other pipeline.
    /// </remarks>
    public static readonly MarkdownPipeline SAFE_MARKDOWN_PIPELINE = CreateDisplayBuilder().Build();

    /// <summary>
    /// The pipeline for the messages of a chat: the safe pipeline, but each line break of the text stays one, and
    /// MathJax typesets the formulas which MudMarkdown cannot show.
    /// </summary>
    public static readonly MarkdownPipeline CHAT_MARKDOWN_PIPELINE = CreateDisplayBuilder()
        .UseSoftlineBreakAsHardlineBreak()
        .Use<MathJaxFormulaExtension>()
        .Build();

    /// <summary>
    /// The pipeline for code which reads a Markdown text instead of showing it, such as to find its tables or to write
    /// it into a Word document. It leaves images and links as they are.
    /// </summary>
    /// <remarks>
    /// Never show a text with this pipeline: it would load the images of the text from the web.
    /// </remarks>
    public static readonly MarkdownPipeline READING_MARKDOWN_PIPELINE = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .DisableHtml()
        .Use<LineBreakTagExtension>()
        .Build();

    /// <summary>
    /// The pipeline for text AI Studio read from somewhere else, such as a document or a passage of
    /// a data source: the safe pipeline without math.
    /// </summary>
    /// <remarks>
    /// Such text uses the dollar sign for prices, and a PDF puts it among the characters it could
    /// not read in a figure. Taken for math, the text between two of them would turn into a formula
    /// which nobody wrote, without its spaces.
    /// </remarks>
    public static readonly MarkdownPipeline CONTENT_MARKDOWN_PIPELINE = CreateContentBuilder().Build();

    /// <summary>
    /// The pipeline for a mail of the user: the one for text from somewhere else, but each line break
    /// of the text stays one, and AI Studio asks before it opens a link.
    /// </summary>
    public static readonly MarkdownPipeline MAIL_MARKDOWN_PIPELINE = CreateContentBuilder()
        .UseSoftlineBreakAsHardlineBreak()
        .Use<MailLinkExtension>()
        .Build();

    private static MarkdownPipelineBuilder CreateContentBuilder()
    {
        var builder = CreateDisplayBuilder();
        builder.Extensions.TryRemove<MathExtension>();
        return builder;
    }

    /// <summary>
    /// Starts a pipeline for showing a text, with everything the pipelines for showing one have in common.
    /// </summary>
    /// <remarks>
    /// Some extensions of Markdig read notations which MudMarkdown does not know. It then leaves them out, such as the "{x}"
    /// in "the set {x}", or shows them in red, such as the "^2 + y^" in "x^2 + y^2". Without these extensions, the text stays
    /// as its author wrote it.
    /// </remarks>
    private static MarkdownPipelineBuilder CreateDisplayBuilder()
    {
        var builder = new MarkdownPipelineBuilder().UseAdvancedExtensions().DisableHtml().Use<MarkdownDisplayExtension>().Use<LineBreakTagExtension>();
        builder.Extensions.TryRemove<AbbreviationExtension>();
        builder.Extensions.TryRemove<AlertExtension>();
        builder.Extensions.TryRemove<CitationExtension>();
        builder.Extensions.TryRemove<CustomContainerExtension>();
        builder.Extensions.TryRemove<DefinitionListExtension>();
        builder.Extensions.TryRemove<FigureExtension>();
        builder.Extensions.TryRemove<FooterExtension>();
        builder.Extensions.TryRemove<GenericAttributesExtension>();

        // Of the extra emphases, MudMarkdown knows only the text struck through:
        builder.Extensions.TryRemove<EmphasisExtraExtension>();
        return builder.UseEmphasisExtras(EmphasisExtraOptions.Strikethrough);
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

        var document = Markdig.Markdown.Parse(markdownText, READING_MARKDOWN_PIPELINE);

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