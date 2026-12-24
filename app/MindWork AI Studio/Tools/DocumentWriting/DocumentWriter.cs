using AIStudio.Tools.Services;
using AIStudio.Tools.Word;

namespace AIStudio.Tools.DocumentWriting;

/// <summary>
/// Writes Markdown as a document, e.g., a Word file, without asking or telling the user anything.
/// </summary>
/// <remarks>
/// A document comes about in one of two ways. Into a template, AI Studio writes the text itself, see Tools/Word; Pandoc
/// only converts the formulas then, when it is there, see WordFormulaConverter. Without a template, Pandoc converts the
/// text, so the caller makes sure that Pandoc is available.
///
/// The export of a chat message, a batch run, and the tool which creates documents all write through this class, so the
/// same text gives the same document everywhere. What belongs to only one of them, e.g., the save dialog or the
/// messages of the export, stays there.
/// </remarks>
internal static class DocumentWriter
{
    /// <summary>
    /// Reads a text as the Word writer reads it, split into its blocks.
    /// </summary>
    /// <param name="markdown">The text of the document.</param>
    /// <param name="disclosure">The notice that AI generated the text, see AIGeneratedContentDisclosureService.DisclosureOf; empty for none.</param>
    /// <param name="logger">Where to report why the text cannot be read.</param>
    /// <returns>The content; null when the parser of Markdown refuses the text, e.g., because it nests too deeply.</returns>
    public static WordContent? ContentOf(string markdown, string disclosure, ILogger logger)
    {
        try
        {
            return WordContent.Of(markdown, disclosure);
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "The text of the document cannot be read as Markdown, so it cannot go into a document template.");
            return null;
        }
    }

    /// <summary>
    /// Writes a document.
    /// </summary>
    /// <remarks>
    /// Pandoc reports a failure as an outcome, cf. PandocExport.ConvertAsync. Writing into a template throws instead,
    /// e.g., when the template cannot be read or the target is open in another program.
    /// </remarks>
    /// <param name="request">What to write, and where.</param>
    /// <param name="rustService">The Rust service, used to build the calls of Pandoc.</param>
    /// <param name="logger">Where to report what the document lacks.</param>
    /// <param name="token">The cancellation token. Canceling leaves the target as it was, except that Pandoc may have begun to write it.</param>
    /// <returns>How it ended, and what the reader of the document should know about it.</returns>
    /// <exception cref="OperationCanceledException">Writing into a template was canceled.</exception>
    public static async Task<DocumentWriteResult> WriteAsync(DocumentWriteRequest request, RustService rustService, ILogger logger, CancellationToken token)
    {
        var wholeText = AIGeneratedContentDisclosureService.AppendDisclosure(request.Markdown, request.Disclosure);
        if (request.Template is { } template)
            return await WriteIntoTemplateAsync(template, wholeText, request.TargetPath, rustService, logger, token);

        var isWritten = await PandocExport.ConvertAsync(rustService, wholeText, request.TargetPath, request.Format, token);
        return new(isWritten ? DocumentWriteOutcome.WRITTEN : DocumentWriteOutcome.CONVERSION_FAILED);
    }

    /// <summary>
    /// Fills a template as its plan says, or writes the text into it without one.
    /// </summary>
    /// <remarks>
    /// Only Word templates serve a format so far, cf. FileExportFormatExtensions.DocumentTemplateFilter, so the Word
    /// writer takes every template.
    /// </remarks>
    private static async Task<DocumentWriteResult> WriteIntoTemplateAsync(DocumentWriteTemplate template, string wholeText, string targetPath, RustService rustService, ILogger logger, CancellationToken token)
    {
        var preparation = template.PrepareFillingAsync is { } prepareFillingAsync ? await prepareFillingAsync(token) : null;
        token.ThrowIfCancellationRequested();

        var conversion = await WordFormulaConverter.ConvertAsync(rustService, template.Content, preparation?.Filling?.Plan, token);
        if (preparation?.Filling is { } filling)
        {
            var result = await WordDocumentFile.CreateAsync(template.FilePath, targetPath, template.Content, filling, template.HeadingLevels, logger, token, conversion.Formulas);
            return new(OutcomeOf(result.Outcome is not WordFillOutcome.TEMPLATE_CHANGED_MEANWHILE), preparation, result, conversion.Outcome);
        }

        var isWritten = await WordDocumentFile.CreateAsync(template.FilePath, targetPath, wholeText, template.HeadingLevels, logger, token, template.Placeholders, conversion.Formulas);
        return new(OutcomeOf(isWritten), preparation, FormulaOutcome: conversion.Outcome);
    }

    private static DocumentWriteOutcome OutcomeOf(bool isWritten) => isWritten ? DocumentWriteOutcome.WRITTEN : DocumentWriteOutcome.TEMPLATE_CHANGED_MEANWHILE;
}