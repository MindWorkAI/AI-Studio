using System.Text;

using AIStudio.Chat;
using AIStudio.Tools.CodeHighlighting;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;

using Markdig.Extensions.Mathematics;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace AIStudio.Tools;

public static class PlainFileExport
{
    private static readonly ILogger LOGGER = Program.LOGGER_FACTORY.CreateLogger(nameof(PlainFileExport));

    private static string TB(string fallbackEn) => I18N.I.T(fallbackEn, typeof(PlainFileExport).Namespace, nameof(PlainFileExport));

    /// <summary>
    /// Reads every file a message holds, in the order they appear in it.
    /// </summary>
    /// <remarks>
    /// Three kinds of files end up in an answer. Almost always it is a Markdown table written with
    /// pipes, which is what a model produces on its own; we turn its cells into a file. Besides,
    /// every fenced code block is a file. A model marks it as a format we write, such as html, latex,
    /// markdown, or csv, whenever it was asked for a web page, a document, or data; any other block
    /// is code, in whatever language the model named, or in none. Either way, the block already is
    /// the finished file: we hand it through untouched rather than taking it apart and reassembling
    /// it. Only a table in a block gets the guard against formulas, see CsvWriter.GuardFormulas. We
    /// do not judge what the block holds, either. A browser shows a fragment of HTML just as
    /// well as an entire page, and a LaTeX fragment or a few lines of code are still what the user
    /// asked for. Last, every formula the chat shows on its own is a file of LaTeX, see
    /// MarkdownRenderPlanner, whether the model wrote it between $$ or into a code block of LaTeX.
    /// </remarks>
    /// <param name="plan">The text of the message as the chat renders it: the position of each file
    /// refers to its source.</param>
    /// <param name="separator">The separator to write a Markdown table with, see CsvWriter.SeparatorFor.</param>
    /// <returns>The files, or an empty list when the message holds none.</returns>
    internal static IReadOnlyList<MessageFile> ExtractFiles(MarkdownRenderPlan plan, char separator)
    {
        var markdown = plan.Source;
        if (string.IsNullOrWhiteSpace(markdown))
            return [];

        //
        // We let Markdig do the reading. It is already part of the app, the pipeline we reuse has
        // table support switched on, and it knows every corner of the syntax that a regular
        // expression of ours would have to learn one bug at a time.
        //
        var document = Markdig.Markdown.Parse(markdown, Markdown.READING_MARKDOWN_PIPELINE);

        //
        // What a file is about stands above it, not in it: models introduce their tables and code
        // blocks with a heading. We remember every heading with its position so that each file can
        // take the last one before it. A table falls back to its own first column heading when there
        // is none; a code block has nothing comparable and stays without a caption.
        //
        var headings = document.Descendants<HeadingBlock>()
            .Select(heading => (Position: heading.Span.Start, Text: ToPlainText(heading)))
            .Where(heading => !string.IsNullOrWhiteSpace(heading.Text))
            .OrderBy(heading => heading.Position)
            .ToList();

        var formulas = plan.Segments.Where(segment => segment.Type is MarkdownRenderSegmentType.MATH_BLOCK).ToList();
        var tables = document.Descendants<Table>()
            .Select(table => (Position: table.Span.Start, File: Read(table, separator)));

        //
        // Markdig reads a formula between $$ as a MathBlock, which is a fenced code block as well, and
        // a code block of LaTeX the chat shows as a formula is a fenced code block, too. Each of them
        // is a formula of the plan instead, which the chat renders with the button to save it:
        //
        var codeBlocks = document.Descendants<FencedCodeBlock>()
            .Where(block => block is not MathBlock && !formulas.Any(formula => formula.FileStart <= block.Span.Start && block.Span.Start < formula.Start))
            .Select(block => (Position: block.Span.Start, File: Read(block)));

        var formulaFiles = formulas.Select(formula => (Position: formula.FileStart, File: (FoundFile?)ReadFormula(formula.GetContent(markdown))));

        //
        // Tables and code blocks are counted apart, formulas among the code blocks. The menu falls
        // back to that number when a heading cannot tell two files apart, and "Table 2" has to be
        // the second table of the answer, not the second entry of the menu.
        //
        var numberOfTables = 0;
        var numberOfCodeBlocks = 0;
        return tables.Concat(codeBlocks).Concat(formulaFiles)
            .Where(entry => entry.File is not null)
            .OrderBy(entry => entry.Position)
            .Select(entry => new MessageFile(
                entry.File!.Format.IsTabular ? ++numberOfTables : ++numberOfCodeBlocks,
                entry.Position,
                Caption: HeadingAbove(entry.Position) is { Length: > 0 } heading ? heading : entry.File!.Fallback,
                entry.File!.Format,
                entry.File!.Language,
                entry.File!.Content))
            .ToList();

        string HeadingAbove(int position) => headings.LastOrDefault(heading => heading.Position < position).Text ?? string.Empty;
    }

    /// <summary>
    /// A file read out of a table or a code block, before ExtractFiles knows where it stands in the message.
    /// </summary>
    /// <param name="Fallback">What the file is about when no heading stands above it.</param>
    /// <param name="Format">The format the file is written as.</param>
    /// <param name="Language">The language of the code, or NONE when the format is not SOURCE_CODE.</param>
    /// <param name="Content">The finished file content.</param>
    private sealed record FoundFile(string Fallback, FileExportFormat Format, SourceCodeLanguage Language, string Content);

    /// <summary>
    /// Turns a formula into a file of LaTeX, between \[ and \] as a formula of its own, so that it can be
    /// pasted into a document as it is.
    /// </summary>
    private static FoundFile ReadFormula(string formula) => new(string.Empty, FileExportFormat.LATEX, SourceCodeLanguage.NONE, $"\\[\n{formula}\n\\]");

    /// <summary>
    /// Turns a Markdown table into a file.
    /// </summary>
    private static FoundFile? Read(Table table, char separator)
    {
        var rows = table.OfType<TableRow>()
            .Select(row => row.OfType<TableCell>().Select(ToPlainText).ToArray())
            .Where(fields => fields.Length > 0)
            .ToList();

        if (rows.Count is 0)
            return null;

        var text = new StringBuilder();
        foreach (var fields in rows)
            text.Append(CsvWriter.ToRow(separator, fields)).Append(CsvWriter.ROW_END);

        return new(rows[0].FirstOrDefault() ?? string.Empty, FileExportFormat.CSV, SourceCodeLanguage.NONE, text.ToString());
    }

    /// <summary>
    /// Turns a fenced code block into a file: in the format the model marked it as, when we write
    /// that format, and as code in its language otherwise. A block which names no language is saved in
    /// the one its code is written in, see CodeLanguageDetector, so that it gets the same language as
    /// its highlighting.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A block the model never closed is left out. That happens when an answer broke off, at the
    /// output limit of the model for example, and the file would end wherever the answer did: half
    /// a web page, half a table, or half a program is nothing anybody wants to save.
    /// </para>
    /// <para>
    /// A table gets the guard against formulas, just as a table written with pipes does. Its fields
    /// come from the model, which a prompt injection may steer, and a spreadsheet would compute the
    /// ones which start like a formula.
    /// </para>
    /// </remarks>
    private static FoundFile? Read(FencedCodeBlock block)
    {
        if (block.ClosingFencedCharCount is 0)
            return null;

        var content = block.Lines.ToString();
        var language = CodeLanguageDetector.FenceLanguageOf(block.Info, content);
        if (!FileExportFormat.TryFromCodeFenceLanguage(language, out var format))
            return new(string.Empty, FileExportFormat.SOURCE_CODE, SourceCodeLanguages.FromCodeFenceLanguage(language), content);

        if (!format.IsTabular)
            return new(string.Empty, format, SourceCodeLanguage.NONE, content);

        var blockSeparator = format is FileExportFormat.TSV ? '\t' : ',';
        var firstLine = content.AsSpan();
        var lineEnd = firstLine.IndexOf('\n');
        if (lineEnd >= 0)
            firstLine = firstLine[..lineEnd];

        var separatorPosition = firstLine.IndexOf(blockSeparator);
        var fallback = (separatorPosition >= 0 ? firstLine[..separatorPosition] : firstLine).Trim().Trim('"').ToString();

        return new(fallback, format, SourceCodeLanguage.NONE, CsvWriter.GuardFormulas(content));
    }

    /// <summary>
    /// Reads the text of a table cell or a heading, without the Markdown which decorates it.
    /// </summary>
    /// <remarks>
    /// A spreadsheet has no use for the asterisks around a bold number: they would keep it from
    /// being recognized as a number. So we keep what a reader would read and drop the rest.
    /// </remarks>
    internal static string ToPlainText(MarkdownObject container)
    {
        //
        // A leaf block, a heading for example, keeps its text in an inline container of its own.
        // Asking the block itself for its descendants walks its child blocks, and a leaf block has
        // none, so we would get nothing back. A table cell is a container block and needs the
        // opposite: its text sits in the paragraphs below it.
        //
        var inlines = container is LeafBlock leafBlock
            ? leafBlock.Inline?.Descendants<LeafInline>() ?? []
            : container.Descendants<LeafInline>();

        var text = new StringBuilder();
        foreach (var inline in inlines)
            switch (inline)
            {
                case CodeInline code:
                    text.Append(code.Content);
                    break;

                case LiteralInline literal:
                    text.Append(literal.Content.AsSpan());
                    break;

                case HtmlEntityInline entity:
                    text.Append(entity.Transcoded.AsSpan());
                    break;

                case AutolinkInline autolink:
                    text.Append(autolink.Url);
                    break;

                // A cell holds one line in a file, so a line break inside it becomes a space:
                case LineBreakInline:
                    text.Append(' ');
                    break;
            }

        return text.ToString().Trim();
    }

    /// <summary>
    /// Writes the given text to a plain text file as it is and lets the user save it.
    /// </summary>
    /// <remarks>
    /// Nothing is converted here, which is what sets this apart from DocumentExport.ToDocument. A web
    /// page or a LaTeX document the model wrote is a finished file already and comes through here;
    /// an entire answer in one of these formats is Markdown and goes to Pandoc instead.
    /// </remarks>
    /// <param name="rustService">The Rust service, used for the save dialog.</param>
    /// <param name="dialogTitle">The title of the save dialog. The caller knows what the user is
    /// looking at, a chat message or the result of an assistant, so the caller names it.</param>
    /// <param name="format">The format to write. Must be a plain text format, see
    /// FileExportFormatExtensions.IsPlainText.</param>
    /// <param name="fileContent">The finished file. The caller decides whether that is the entire
    /// message or one file out of it.</param>
    /// <param name="fileName">What the file is about, used to suggest a name in the save dialog.
    /// Null falls back to a generic name.</param>
    /// <returns>True, when the file was written.</returns>
    public static async Task<bool> ToFile(RustService rustService, string dialogTitle, FileExportFormat format, string fileContent, string? fileName = null)
    {
        if (!format.IsPlainText || format.FileTypeFilter is not { } fileTypeFilter)
            throw new ArgumentOutOfRangeException(nameof(format), format, "AI Studio cannot write this format itself.");

        return await WriteFile(rustService, dialogTitle, format, fileTypeFilter, format.ToSuggestedFileName(fileName), format.FileEncoding, fileContent);
    }

    /// <summary>
    /// Writes one file out of a message as it is and lets the user save it.
    /// </summary>
    /// <remarks>
    /// Unlike an entire message, such a file knows more about itself than its format says, so the
    /// file names its type, the name the save dialog suggests, and its encoding.
    /// </remarks>
    /// <param name="rustService">The Rust service, used for the save dialog.</param>
    /// <param name="dialogTitle">The title of the save dialog.</param>
    /// <param name="file">The file, as ExtractFiles read it out of the message. Its format must be a
    /// plain text format, see FileExportFormatExtensions.IsPlainText.</param>
    /// <param name="fileContent">The finished file, see ContentExtensions.ToExportContent.</param>
    /// <param name="fileName">What the file is about, used to suggest a name in the save dialog.
    /// Null falls back to a generic name.</param>
    /// <returns>True, when the file was written.</returns>
    public static async Task<bool> ToFile(RustService rustService, string dialogTitle, MessageFile file, string fileContent, string? fileName = null)
    {
        if (!file.Format.IsPlainText || file.ToFileTypeFilter() is not { } fileTypeFilter)
            throw new ArgumentOutOfRangeException(nameof(file), file.Format, "AI Studio cannot write this format itself.");

        return await WriteFile(rustService, dialogTitle, file.Format, fileTypeFilter, file.ToSuggestedFileName(fileName), file.ToFileEncoding(), fileContent);
    }

    private static async Task<bool> WriteFile(RustService rustService, string dialogTitle, FileExportFormat format, FileTypeFilter fileTypeFilter, string suggestedFileName, Encoding encoding, string fileContent)
    {
        var response = await rustService.SaveFile(dialogTitle, [fileTypeFilter], suggestedFileName);
        if (response.UserCancelled)
        {
            LOGGER.LogInformation("User cancelled the save dialog.");
            return false;
        }

        LOGGER.LogInformation("The user chose the path '{SaveFilePath}' for the {ExportFormat} export.", response.SaveFilePath, format);

        await using var feedback = new FileExportFeedback();
        feedback.ShowRunning(response.SaveFilePath);
        try
        {
            await File.WriteAllTextAsync(response.SaveFilePath, fileContent, encoding);
            await feedback.SucceededAsync(AppIcons.SUCCESS, TB("The export succeeded."), response.SaveFilePath, true);

            return true;
        }
        catch (Exception ex)
        {
            LOGGER.LogError(ex, "Error during {ExportFormat} export.", format);
            await MessageBus.INSTANCE.SendError(new(AppIcons.ERROR, TB("The export failed.")));
            return false;
        }
    }
}