using AIStudio.Chat;
using AIStudio.Settings;
using AIStudio.Tools.DocumentSegments;
using AIStudio.Tools.OpenXml;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Services;
using AIStudio.Tools.Word;

namespace AIStudio.Tools;

/// <summary>
/// Exports content as a document the user saves, e.g., a Word file.
/// </summary>
/// <remarks>
/// A document comes about in one of two ways. Exported into a document template, AI Studio writes it
/// into the template itself, see Tools/Word. Without a template, Pandoc converts the
/// content. Everything around the conversion is the same for both: the text, the notice that AI
/// generated it, the save dialog, and what the user hears about the export.
/// </remarks>
public static class DocumentExport
{
    private static readonly ILogger LOGGER = Program.LOGGER_FACTORY.CreateLogger(nameof(DocumentExport));

    private static string TB(string fallbackEn) => I18N.I.T(fallbackEn, typeof(DocumentExport).Namespace, nameof(DocumentExport));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(DocumentExport).Namespace, nameof(DocumentExport));

    /// <summary>
    /// Converts the given content to a document and lets the user save it.
    /// </summary>
    /// <param name="rustService">The Rust service, used for the save dialog and for Pandoc.</param>
    /// <param name="pandocAvailability">Makes sure Pandoc is there and offers its installation.</param>
    /// <param name="disclosureService">Ends the text with the notice that AI generated it, when that is
    /// switched on. Null for content which never gets the notice, such as the answer of the prompt
    /// optimizer, which is meant for another model.</param>
    /// <param name="dialogTitle">The title of the save dialog. The caller knows what the user is
    /// looking at, a chat message or the result of an assistant, so the caller names it.</param>
    /// <param name="format">The format to write. Must be a format which uses Pandoc.</param>
    /// <param name="markdownContent">The content to export.</param>
    /// <param name="fileName">What the document is about, used to suggest a name in the save dialog.
    /// Null falls back to a generic name.</param>
    /// <param name="documentTemplate">The template to export into; null to let Pandoc write the document.
    /// It has to serve the format, cf. DocumentTemplate.Serves.</param>
    /// <returns>True, when the document was written.</returns>
    public static async Task<bool> ToDocument(RustService rustService, PandocAvailabilityService pandocAvailability, AIGeneratedContentDisclosureService? disclosureService, string dialogTitle, FileExportFormat format, IContent markdownContent, string? fileName = null, DocumentTemplate? documentTemplate = null)
    {
        if (!format.UsesPandoc || format.FileTypeFilter is not { } fileTypeFilter)
            throw new ArgumentOutOfRangeException(nameof(format), format, "Pandoc cannot write this format.");

        if (documentTemplate is not null && !documentTemplate.Serves(format))
            throw new ArgumentOutOfRangeException(nameof(documentTemplate), documentTemplate.FilePath, $"The document template cannot serve the format {format}.");

        //
        // We read the text before we ask for a path: when there is nothing to convert, the user
        // should learn that right away instead of picking a file first and getting an error afterwards.
        //
        if (!markdownContent.TryGetExportMarkdown(out var markdownText, format.FollowsPageAnchors))
        {
            LOGGER.LogWarning("Cannot export the content as {ExportFormat}, because it carries no text.", format);
            await MessageBus.INSTANCE.SendError(new(AppIcons.WARNING, TB("Only text messages can be exported.")));
            return false;
        }

        markdownText = disclosureService?.AddDisclosureToMarkdown(markdownText) ?? markdownText;

        //
        // For the same reason, we look for the template first. On a background thread, because a
        // template on a network share which is not connected can take a while to answer:
        //
        if (documentTemplate is not null && !await Task.Run(() => File.Exists(documentTemplate.FilePath)))
        {
            LOGGER.LogWarning("The file '{FilePath}' of the document template '{DocumentTemplateName}' cannot be found.", documentTemplate.FilePath, documentTemplate.Name);
            await MessageBus.INSTANCE.SendError(new(AppIcons.FILE_NOT_FOUND, string.Format(TA("The file of the document template '{0}' cannot be found. Please check the template in the settings."), documentTemplate.Name)));
            return false;
        }

        if (documentTemplate is not null && !await FitsIntoMemoryAsync(documentTemplate))
            return false;

        var response = await rustService.SaveFile(dialogTitle, [fileTypeFilter], format.ToSuggestedFileName(fileName));
        if (response.UserCancelled)
        {
            LOGGER.LogInformation("User cancelled the save dialog.");
            return false;
        }

        LOGGER.LogInformation("The user chose the path '{SaveFilePath}' for the {ExportFormat} export.", response.SaveFilePath, format);

        // Only Pandoc needs to be installed. The service reports a missing Pandoc to the user itself, so we only act on the outcome:
        if (documentTemplate is null && !(await pandocAvailability.EnsureAvailabilityAsync(showSuccessMessage: false, showDialog: true)).IsAvailable)
            return false;

        //
        // The export runs from here on. Before, the user may still be looking at the dialog which
        // offers to install Pandoc, and a notification that we save would be wrong there:
        //
        await using var feedback = new FileExportFeedback();
        feedback.ShowRunning(response.SaveFilePath);
        var isWritten = documentTemplate is null
            ? await PandocExport.ConvertAsync(rustService, markdownText, response.SaveFilePath, format)
            : await WriteIntoTemplateAsync(documentTemplate, markdownContent, markdownText, response.SaveFilePath);

        if (!isWritten)
        {
            var message = documentTemplate is null
                ? TB("The export failed.")
                : string.Format(TA("The export into the document template '{0}' failed. Please check that the template can be read and that the target file is not open in another program."), documentTemplate.Name);

            await MessageBus.INSTANCE.SendError(new(AppIcons.ERROR, message));
            return false;
        }

        await feedback.SucceededAsync(AppIcons.SUCCESS, TB("The export succeeded."), response.SaveFilePath, true);
        return true;
    }

    /// <summary>
    /// Checks that the XML of a template fits into the memory of this computer, before the user chooses a path, and
    /// tells the user when it does not, see WordDocumentFile.MaxTemplateXmlSize.
    /// </summary>
    /// <remarks>
    /// A template which cannot be read passes: the export tells the user about it then, with the reason in the log.
    /// </remarks>
    private static async Task<bool> FitsIntoMemoryAsync(DocumentTemplate documentTemplate)
    {
        long xmlSize;
        try
        {
            xmlSize = await Task.Run(() => PackageSkeleton.XmlSizeOf(documentTemplate.FilePath));
        }
        catch (Exception e)
        {
            LOGGER.LogWarning(e, "Cannot read the size of the document template '{DocumentTemplateName}' at '{FilePath}'.", documentTemplate.Name, documentTemplate.FilePath);
            return true;
        }

        var maxXmlSize = WordDocumentFile.MaxTemplateXmlSize;
        if (xmlSize <= maxXmlSize)
            return true;

        LOGGER.LogWarning("The XML of the document template '{DocumentTemplateName}' at '{FilePath}' takes {XmlSize} bytes, more than the {MaxXmlSize} bytes which fit into the memory of this computer.", documentTemplate.Name, documentTemplate.FilePath, xmlSize, maxXmlSize);
        await MessageBus.INSTANCE.SendError(new(AppIcons.DOCUMENT_TEMPLATE, string.Format(TA("Without its pictures, the document template '{0}' takes {1} MB. With the memory of this computer, AI Studio can write into templates of up to {2} MB. Please choose another template or export without one."), documentTemplate.Name, DocumentMemoryBudget.MegabytesOf(xmlSize), DocumentMemoryBudget.MegabytesOf(maxXmlSize))));
        return false;
    }

    /// <summary>
    /// Writes the Markdown into the template, and the document into the target.
    /// </summary>
    /// <remarks>
    /// Only Word templates serve an export so far, cf. FileExportFormatExtensions.DocumentTemplateFilter,
    /// so the Word writer takes every template. Like PandocExport.ConvertAsync, this says nothing to
    /// the user and reports only whether the document was written.
    ///
    /// The top heading level of the answer becomes the first heading level of the template, or the
    /// one below the heading it starts with, when that one fills the title box of the template, see
    /// WordHeadingLevels. They are read from the answer alone: the sources below it always start
    /// with a heading of the first level.
    /// </remarks>
    private static async Task<bool> WriteIntoTemplateAsync(DocumentTemplate documentTemplate, IContent content, string markdownText, string targetPath)
    {
        try
        {
            var headingLevels = content.TryGetMarkdownText(out var answer) ? MarkdownWordConverter.HeadingLevelsOf(answer) : WordHeadingLevels.AS_THEY_ARE;
            if (!await WordDocumentFile.CreateAsync(documentTemplate.FilePath, targetPath, markdownText, headingLevels, LOGGER, CancellationToken.None))
            {
                LOGGER.LogWarning("The document template '{DocumentTemplateName}' at '{FilePath}' changed while the export was written into it.", documentTemplate.Name, documentTemplate.FilePath);
                return false;
            }

            LOGGER.LogInformation("Exporting into the document template '{DocumentTemplateName}' succeeded.", documentTemplate.Name);
            return true;
        }
        catch (Exception e)
        {
            LOGGER.LogError(e, "Exporting into the document template '{DocumentTemplateName}' at '{FilePath}' failed.", documentTemplate.Name, documentTemplate.FilePath);
            return false;
        }
    }
}