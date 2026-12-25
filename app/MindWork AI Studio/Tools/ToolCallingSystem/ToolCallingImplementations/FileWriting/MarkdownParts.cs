using System.Text;

using AIStudio.AIOperations.DocumentTemplateFilling;
using AIStudio.Tools.DocumentWriting;
using AIStudio.Tools.Word;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// The Markdown texts of a call, joined into the one content which the Word writer takes.
/// </summary>
/// <remarks>
/// The model passes one text for each placeholder which takes Markdown, while a plan places the blocks of a single
/// content by their IDs, see WordContent. So the texts follow each other with a line across the page in between, which
/// the writer leaves out, and each text learns the IDs of its own blocks. This only works when no text runs on into the next
/// one, e.g., through a code block which it never closes.
/// </remarks>
/// <param name="templateName">The name of the template, for the refusals.</param>
/// <param name="logger">Where to report why a text cannot be read.</param>
internal sealed class MarkdownParts(string templateName, ILogger logger)
{
    /// <summary>
    /// Ends a paragraph, a list, or a table, and is no block of the content itself.
    /// </summary>
    private const string SEPARATOR = "\n\n---\n\n";

    private readonly StringBuilder markdown = new();
    private string lastName = string.Empty;
    private string lastText = string.Empty;
    private int lastCount;
    private int count;

    /// <summary>
    /// The texts so far, as one.
    /// </summary>
    public string Markdown => this.markdown.ToString();

    /// <summary>
    /// Adds a text.
    /// </summary>
    /// <param name="name">The placeholder which takes the text, as the refusals name it.</param>
    /// <param name="text">The Markdown.</param>
    /// <returns>The IDs of its blocks, in their order; none for a text without any block.</returns>
    /// <exception cref="ToolExecutionBlockedException">The text cannot be read, or the one before it would run on into it.</exception>
    public List<string> Add(string name, string text)
    {
        // Not trimmed at its beginning, where spaces may indent a code block:
        var part = text.ReplaceLineEndings("\n").TrimStart('\n').TrimEnd();
        if (string.IsNullOrWhiteSpace(part))
            return [];

        if (this.markdown.Length > 0)
        {
            this.CheckThatTheLastTextEnds();
            this.markdown.Append(SEPARATOR);
        }

        this.markdown.Append(part);
        this.lastName = name;
        this.lastText = part;
        this.lastCount = this.Read(name, part).Blocks.Count;

        var first = this.count;
        this.count += this.lastCount;
        return Enumerable.Range(first, this.lastCount).Select(DocumentTemplateFillingChecker.ContentBlockIdOf).ToList();
    }

    /// <summary>
    /// Joins the texts.
    /// </summary>
    /// <param name="disclosure">The notice that AI generated the content; empty for none.</param>
    /// <exception cref="InvalidDataException">The texts have other blocks together than each on its own, so the IDs would lead to the wrong ones.</exception>
    public WordContent Join(string disclosure)
    {
        var content = WordContent.Of(this.Markdown, disclosure);
        return content.Blocks.Count == this.count
            ? content
            : throw new InvalidDataException($"The texts for the document template have {this.count} blocks on their own, but {content.Blocks.Count} together.");
    }

    private void CheckThatTheLastTextEnds()
    {
        if (this.Read(this.lastName, $"{this.lastText}{SEPARATOR}x").Blocks.Count != this.lastCount + 1)
            throw DocumentTemplateRefusals.OpenMarkdown(templateName, this.lastName);
    }

    private WordContent Read(string name, string text) => DocumentWriter.ContentOf(text, string.Empty, logger) ?? throw DocumentTemplateRefusals.UnreadableMarkdown(templateName, name);
}