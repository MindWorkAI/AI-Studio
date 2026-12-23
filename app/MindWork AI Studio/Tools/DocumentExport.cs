using AIStudio.Chat;
using AIStudio.Settings;
using AIStudio.Tools.DocumentSegments;
using AIStudio.Tools.DocumentTemplateFilling;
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
/// into the template itself, see Tools/Word; when the export knows where its content comes from, an AI
/// task first works out what goes where in the template, see DocumentTemplateFillingService. Pandoc only
/// converts the formulas then, when it is there, see WordFormulaConverter. Without a template, Pandoc
/// converts the content. Everything around the conversion is the same for both: the
/// text, the notice that AI generated it, the save dialog, and what the user hears about the export.
/// After the save dialog, the export runs apart from the window, so that the user may go on elsewhere
/// meanwhile; its notification shows the steps of the AI task and lets the user cancel it.
/// </remarks>
public static class DocumentExport
{
    /// <summary>
    /// How many parts of the content or places of a template which a filled template lacks a message names at most.
    /// </summary>
    private const int MAX_NAMED_PARTS = 3;

    /// <summary>
    /// How many characters of such a part or place a message shows at most.
    /// </summary>
    private const int MAX_NAMED_LENGTH = 40;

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
    /// <param name="filling">What the export needs to fill the template through the AI task, see
    /// DocumentExportFilling.Of; null to write the content in place of the sample text of the template.</param>
    /// <returns>True, when the document was written.</returns>
    public static async Task<bool> ToDocument(RustService rustService, PandocAvailabilityService pandocAvailability, AIGeneratedContentDisclosureService? disclosureService, string dialogTitle, FileExportFormat format, IContent markdownContent, string? fileName = null, DocumentTemplate? documentTemplate = null, DocumentExportFilling? filling = null)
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

        //
        // The notice that AI generated the text ends the document, when it is switched on. The AI task which fills a
        // template never sees it, so that the AI neither places it nor leaves it out; the writer puts it after the content:
        //
        var disclosure = disclosureService?.DisclosureOf(markdownText) ?? string.Empty;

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

        //
        // The Word writer reads the text as Markdown. A text which the parser refuses, e.g., because it nests too deeply,
        // cannot go into a template, and the user learns that before choosing a path as well:
        //
        WordContent? wordContent = null;
        if (documentTemplate is not null)
        {
            wordContent = await Task.Run(() => ContentOf(markdownText, disclosure));
            if (wordContent is null)
            {
                await MessageBus.INSTANCE.SendError(new(AppIcons.ERROR, string.Format(TA("AI Studio cannot read the text of this content, e.g., because it nests lists or quotes too deeply, so it cannot write the text into the document template '{0}'. Please export it without a template."), documentTemplate.Name)));
                return false;
            }
        }

        var response = await rustService.SaveFile(dialogTitle, [fileTypeFilter], format.ToSuggestedFileName(fileName));
        if (response.UserCancelled)
        {
            LOGGER.LogInformation("User cancelled the save dialog.");
            return false;
        }

        LOGGER.LogInformation("The user chose the path '{SaveFilePath}' for the {ExportFormat} export.", response.SaveFilePath, format);

        // The document replaces the chosen file as a whole, so the template itself would be lost:
        if (documentTemplate is not null && WordDocumentFile.IsTheTemplate(documentTemplate.FilePath, response.SaveFilePath))
        {
            LOGGER.LogWarning("The user chose the file of the document template '{DocumentTemplateName}' itself as the target of the export.", documentTemplate.Name);
            await MessageBus.INSTANCE.SendError(new(AppIcons.ERROR, string.Format(TA("The export would overwrite the file of the document template '{0}' itself. Please export again and choose another file."), documentTemplate.Name)));
            return false;
        }

        // Only Pandoc needs to be installed. The service reports a missing Pandoc to the user itself, so we only act on the outcome:
        if (documentTemplate is null && !(await pandocAvailability.EnsureAvailabilityAsync(showSuccessMessage: false, showDialog: true)).IsAvailable)
            return false;

        //
        // The export runs from here on, apart from the window: the user may go on in another chat or assistant
        // meanwhile, and the export goes on when the user leaves the place where it started. Before, the user may
        // still be looking at the dialog which offers to install Pandoc, and a notification that we save would be
        // wrong there. While the AI task works out what goes where in a template, the notification shows its steps,
        // and the user may cancel the export from there:
        //
        using var progress = new FileExportProgress(canCancel: documentTemplate is not null && filling is not null);
        await using var feedback = new FileExportFeedback();
        feedback.ShowRunning(response.SaveFilePath, progress);
        var token = progress.Token;
        bool isWritten;
        try
        {
            // With a template, the content was read above:
            isWritten = await Task.Run(() => documentTemplate is null || wordContent is null
                ? PandocExport.ConvertAsync(rustService, AIGeneratedContentDisclosureService.AppendDisclosure(markdownText, disclosure), response.SaveFilePath, format)
                : FillAndWriteIntoTemplateAsync(rustService, documentTemplate, markdownContent, markdownText, wordContent, disclosure, response.SaveFilePath, filling, progress, token), token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The user knows, and the target holds nothing of the export:
            LOGGER.LogInformation("The user cancelled the export into the document template '{DocumentTemplateName}'.", documentTemplate?.Name);
            return false;
        }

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
    /// Tells what the AI task which fills a document template does in a step, for the notification of the export.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <returns>The text for the user.</returns>
    internal static string StepTextOf(DocumentTemplateFillingStep step) => step switch
    {
        DocumentTemplateFillingStep.ANALYZING_TEMPLATE => TB("The AI is analyzing the document template. This happens once per template..."),
        DocumentTemplateFillingStep.FILLING_TEMPLATE => TB("The AI is deciding what goes where in the document template..."),

        _ => TB("AI Studio is reading the document template..."),
    };

    /// <summary>
    /// Reads the text of an export as the Word writer reads it, split into its blocks.
    /// </summary>
    /// <param name="markdownText">The text to export, with the sources.</param>
    /// <param name="disclosure">The notice that AI generated the text, see AIGeneratedContentDisclosureService.DisclosureOf; empty for none.</param>
    /// <returns>The content; null when the parser of Markdown refuses the text, e.g., because it nests too deeply.</returns>
    internal static WordContent? ContentOf(string markdownText, string disclosure)
    {
        try
        {
            return WordContent.Of(markdownText, disclosure);
        }
        catch (Exception e)
        {
            LOGGER.LogWarning(e, "The text of the export cannot be read as Markdown, so it cannot go into a document template.");
            return null;
        }
    }

    /// <summary>
    /// Fills a template as the AI task plans it, or writes the content in place of its sample text, and writes the
    /// document into the target, apart from the window, see ToDocument.
    /// </summary>
    /// <remarks>
    /// Why the AI task did not fill the template, the user hears only once the document is written: when the template
    /// cannot be read, the export fails as a whole, and a warning that the content takes the place of the sample text
    /// would be wrong.
    /// </remarks>
    /// <param name="rustService">The Rust service, which Pandoc needs to convert the formulas.</param>
    /// <param name="documentTemplate">The template.</param>
    /// <param name="content">The content to export, as it came.</param>
    /// <param name="markdownText">The text to export, with the sources.</param>
    /// <param name="wordContent">The text to export, split into its blocks, see ContentOf.</param>
    /// <param name="disclosure">The notice that AI generated the text, see AIGeneratedContentDisclosureService.DisclosureOf; empty for none.</param>
    /// <param name="targetPath">The file the user chose.</param>
    /// <param name="filling">What the export needs to fill the template through the AI task; null to write the text in place of the sample text.</param>
    /// <param name="progress">The progress of the export, which its notification shows.</param>
    /// <param name="token">Tells that the user canceled the export.</param>
    /// <returns>Whether the document was written.</returns>
    /// <exception cref="OperationCanceledException">The user canceled the export.</exception>
    private static async Task<bool> FillAndWriteIntoTemplateAsync(RustService rustService, DocumentTemplate documentTemplate, IContent content, string markdownText, WordContent wordContent, string disclosure, string targetPath, DocumentExportFilling? filling, FileExportProgress progress, CancellationToken token)
    {
        WordTemplateFilling? templateFilling = null;
        var holdsPlaceholderOfTheContent = false;
        string? whyNotFilled = null;
        if (filling is not null)
        {
            var preparation = await PrepareFillingAsync(documentTemplate, wordContent, filling, progress, token);
            token.ThrowIfCancellationRequested();
            if (preparation.Filling is null)
                whyNotFilled = IssueMessageOf(preparation.Issue, documentTemplate.Name, preparation.HoldsPlaceholderOfTheContent);

            templateFilling = preparation.Filling;
            holdsPlaceholderOfTheContent = preparation.HoldsPlaceholderOfTheContent;

            // While the document is written, the notification names no step:
            progress.Report(string.Empty);
        }

        var conversion = await WordFormulaConverter.ConvertAsync(rustService, wordContent, templateFilling?.Plan, token);
        var isWritten = await WriteIntoTemplateAsync(documentTemplate, content, AIGeneratedContentDisclosureService.AppendDisclosure(markdownText, disclosure), targetPath, filling is null ? null : wordContent, templateFilling, holdsPlaceholderOfTheContent, conversion.Formulas, token);
        if (isWritten && whyNotFilled is not null)
            await TellWhyNotFilledAsync(documentTemplate, whyNotFilled);

        if (isWritten && FormulaNoticeOf(conversion.Outcome) is { } formulaNotice)
            await MessageBus.INSTANCE.SendWarning(new(AppIcons.DOCUMENT_TEMPLATE, formulaNotice));

        return isWritten;
    }

    /// <summary>
    /// Has the AI task work out what goes where in the template, and shows its steps in the notification of the export.
    /// </summary>
    /// <remarks>
    /// An error counts as no usable answer, see DocumentTemplateFillingService.PrepareAsync: the export writes the
    /// content as without the AI task then, and tells the user why.
    /// </remarks>
    /// <returns>What the AI task worked out, also when the export cannot fill the template.</returns>
    /// <exception cref="OperationCanceledException">The user canceled the export.</exception>
    private static async Task<DocumentTemplateFillingPreparation> PrepareFillingAsync(DocumentTemplate documentTemplate, WordContent content, DocumentExportFilling filling, FileExportProgress progress, CancellationToken token)
    {
        // The user hears once, when the AI task is done, what the prompt injection filter removed:
        await using var promptInjectionScope = filling.GuardService.BeginAction();
        return await filling.FillingService.PrepareAsync(documentTemplate.FilePath, content, filling.Source, promptInjectionScope, new DocumentExportStepProgress(progress), token);
    }

    /// <summary>
    /// Returns what filling the placeholders of a prepared template without the AI task needs: what becomes of the
    /// unfilled ones, as the settings of the AI task say, the culture of the language of the user, and the date of today.
    /// </summary>
    private static WordPlaceholderFallbackOptions PlaceholderOptions() => new(Program.SERVICE_PROVIDER.GetRequiredService<SettingsManager>().ConfigurationData.DocumentTemplateFilling.UnfilledFields, I18N.I.Culture, DateOnly.FromDateTime(DateTime.Now));

    /// <summary>
    /// Tells the user that the export wrote the content as without the AI task, rather than filling the template as it planned, and why.
    /// </summary>
    private static async Task TellWhyNotFilledAsync(DocumentTemplate documentTemplate, string message)
    {
        LOGGER.LogWarning("The export did not fill the document template '{DocumentTemplateName}': {Reason}", documentTemplate.Name, message);
        await MessageBus.INSTANCE.SendWarning(new(AppIcons.DOCUMENT_TEMPLATE, message));
    }

    /// <summary>
    /// Tells why an export cannot fill a document template, and what it does instead.
    /// </summary>
    /// <remarks>
    /// Without a plan of the AI task, the content goes into the placeholder of the content of a template which holds one,
    /// see WordPlaceholderFallback, and takes the place of the sample text of any other. Such a template needs no analysis,
    /// so only the issues of the AI task which fills it concern it.
    /// </remarks>
    /// <param name="issue">Why.</param>
    /// <param name="templateName">The name of the template.</param>
    /// <param name="holdsPlaceholderOfTheContent">Whether a placeholder of AI Studio takes the content, see DocumentTemplateFillingPreparation.</param>
    /// <returns>The message for the user.</returns>
    internal static string IssueMessageOf(DocumentTemplateFillingIssue issue, string templateName, bool holdsPlaceholderOfTheContent) => issue switch
    {
        DocumentTemplateFillingIssue.TEMPLATE_UNREADABLE => string.Format(TB("AI Studio cannot read the places of the document template '{0}', so the content takes the place of its sample text instead."), templateName),
        DocumentTemplateFillingIssue.TEMPLATE_TOO_LONG => string.Format(I18N.I.Culture, TB("The document template '{0}' has more than {1} paragraphs and tables, too many for the AI to analyze it, so the content takes the place of its sample text instead. A placeholder of the content tells AI Studio where the content goes without an analysis."), templateName, WordTemplateOutlineReader.MAX_BLOCKS),
        DocumentTemplateFillingIssue.NO_PROVIDER_FOR_ANALYSIS => string.Format(TA("No model may analyze the document template '{0}', so the content takes the place of its sample text instead. Please check the minimum confidence and the model of the AI task which analyzes document templates in the settings."), templateName),
        DocumentTemplateFillingIssue.NO_PROVIDER when holdsPlaceholderOfTheContent => string.Format(TA("No model may see this content and fill the document template '{0}', so the whole content goes into its placeholder of the content instead. Please check the minimum confidence and the model of the AI task which fills document templates in the settings."), templateName),
        DocumentTemplateFillingIssue.NO_PROVIDER => string.Format(TA("No model may see this content and fill the document template '{0}', so the content takes the place of its sample text instead. Please check the minimum confidence and the model of the AI task which fills document templates in the settings."), templateName),
        DocumentTemplateFillingIssue.NO_USABLE_ANALYSIS => string.Format(TB("The AI gave no usable analysis of the document template '{0}', so the content takes the place of its sample text instead."), templateName),

        _ when holdsPlaceholderOfTheContent => string.Format(TB("The AI gave no usable answer about what goes where in the document template '{0}', so the whole content goes into its placeholder of the content instead."), templateName),
        _ => string.Format(TB("The AI gave no usable answer about what goes where in the document template '{0}', so the content takes the place of its sample text instead."), templateName),
    };

    /// <summary>
    /// Tells which parts of the content the AI left out of a filled document template, by how the first ones begin.
    /// </summary>
    /// <remarks>
    /// The AI leaves out a block of the content for a reason, e.g., a remark to the user such as "Here is your letter:",
    /// or a subject which a slot of the template holds already. It may be wrong, so the user learns what the document lacks.
    /// </remarks>
    /// <param name="templateName">The name of the template.</param>
    /// <param name="content">The content of the export.</param>
    /// <param name="omittedBlocks">The indexes of the blocks of the content which the document lacks, at least one.</param>
    /// <returns>The message for the user.</returns>
    internal static string OmissionMessageOf(string templateName, WordContent content, IReadOnlyList<int> omittedBlocks)
    {
        var named = ListOf(omittedBlocks.Select(index => string.Format(TB("'{0}'"), content.BeginningOf(index, MAX_NAMED_LENGTH))), omittedBlocks.Count);
        return omittedBlocks.Count is 1
            ? string.Format(TB("The AI left one part of the content out of the document template '{0}': {1}"), templateName, named)
            : string.Format(TB("The AI left {0} parts of the content out of the document template '{1}': {2}"), omittedBlocks.Count, templateName, named);
    }

    /// <summary>
    /// Tells which places of a filled document template lack the value which the AI chose, because AI Studio cannot
    /// write it there, e.g., into a bookmark which ends within a link.
    /// </summary>
    /// <remarks>
    /// Such a place stays as one which the AI did not fill: as the setting says, its sample text stays, goes, or stays
    /// marked in yellow, as far as the place allows.
    /// </remarks>
    /// <param name="templateName">The name of the template.</param>
    /// <param name="places">What names each such place, see WordFillResult.UnwrittenPlaces; at least one.</param>
    /// <returns>The message for the user.</returns>
    internal static string UnwrittenMessageOf(string templateName, IReadOnlyList<string> places)
    {
        var named = ListOf(places.Select(place => WordOutlineText.Shorten(place, MAX_NAMED_LENGTH) is { Length: > 0 } name ? string.Format(TB("'{0}'"), name) : TB("a field without a name")), places.Count);
        return places.Count is 1
            ? string.Format(TB("The AI chose a value which AI Studio cannot write into the document template '{0}': {1}"), templateName, named)
            : string.Format(TB("The AI chose {0} values which AI Studio cannot write into the document template '{1}': {2}"), places.Count, templateName, named);
    }

    /// <summary>
    /// Returns what the user hears about a filled document template besides the success: which parts of the content the
    /// AI left out, and which values AI Studio cannot write.
    /// </summary>
    /// <param name="templateName">The name of the template.</param>
    /// <param name="content">The content of the export.</param>
    /// <param name="result">How the export ended.</param>
    /// <returns>The messages; none when the document holds everything the plan placed.</returns>
    internal static IEnumerable<string> NoticesOf(string templateName, WordContent content, WordFillResult result)
    {
        if (result.OmittedBlocks.Count > 0)
            yield return OmissionMessageOf(templateName, content, result.OmittedBlocks);

        if (result.UnwrittenPlaces.Count > 0)
            yield return UnwrittenMessageOf(templateName, result.UnwrittenPlaces);
    }

    /// <summary>
    /// Tells why all formulas of a document in a Word template stayed LaTeX.
    /// </summary>
    /// <remarks>
    /// A single formula which Pandoc does not know is worth no notice, as in an export without a template.
    /// </remarks>
    /// <param name="outcome">How it went to turn the formulas into Word formulas.</param>
    /// <returns>The message for the user; null when there is nothing to tell.</returns>
    internal static string? FormulaNoticeOf(WordFormulaOutcome outcome) => outcome switch
    {
        WordFormulaOutcome.NO_PANDOC => TA("The formulas in the document stay LaTeX, because AI Studio needs an up-to-date Pandoc to turn them into Word formulas. You can install Pandoc on the page 'Information' and then export again."),
        WordFormulaOutcome.FAILED => TB("The formulas in the document stay LaTeX, because Pandoc could not turn them into Word formulas. The log of AI Studio tells why."),

        _ => null,
    };

    /// <summary>
    /// Joins the first items of a list for a message, followed by an ellipsis when it has more.
    /// </summary>
    private static string ListOf(IEnumerable<string> items, int count)
    {
        var shown = items.Take(MAX_NAMED_PARTS).ToList();
        if (count > MAX_NAMED_PARTS)
            shown.Add("…");

        return string.Join(", ", shown);
    }

    /// <summary>
    /// Tells why a filled document template lacks the plan of the AI task, and what the export wrote instead.
    /// </summary>
    /// <remarks>
    /// Without the plan, the content goes into the placeholder of the content of a template which holds one, see
    /// WordPlaceholderFallback, and takes the place of the sample text of any other.
    /// </remarks>
    /// <param name="outcome">Why, see WordFillResult.Outcome; anything but FILLED.</param>
    /// <param name="templateName">The name of the template.</param>
    /// <param name="holdsPlaceholderOfTheContent">Whether a placeholder of AI Studio takes the content, see DocumentTemplateFillingPreparation.</param>
    /// <returns>The message for the user.</returns>
    internal static string OutcomeMessageOf(WordFillOutcome outcome, string templateName, bool holdsPlaceholderOfTheContent) => outcome switch
    {
        WordFillOutcome.TEMPLATE_DIFFERS_FROM_ANALYSIS when holdsPlaceholderOfTheContent => string.Format(TB("The document template '{0}' changed while AI Studio filled it, so the whole content goes into its placeholder of the content instead."), templateName),
        WordFillOutcome.TEMPLATE_DIFFERS_FROM_ANALYSIS => string.Format(TB("The document template '{0}' changed while AI Studio filled it, so the content takes the place of its sample text instead."), templateName),

        _ when holdsPlaceholderOfTheContent => string.Format(TB("AI Studio cannot write the content where the AI placed it in the document template '{0}', so the whole content goes into its placeholder of the content instead."), templateName),
        _ => string.Format(TB("AI Studio cannot write the content where the AI placed it in the document template '{0}', so the content takes the place of its sample text instead."), templateName),
    };

    /// <summary>
    /// Writes the Markdown into the template, and the document into the target.
    /// </summary>
    /// <remarks>
    /// Only Word templates serve an export so far, cf. FileExportFormatExtensions.DocumentTemplateFilter,
    /// so the Word writer takes every template. Like PandocExport.ConvertAsync, this reports only whether
    /// the document was written, except that it tells the user when it could not fill the template as
    /// the AI task planned, and wrote the content as without it instead, which parts of
    /// the content the AI left out of a filled template, and which values AI Studio cannot write into it.
    ///
    /// The top heading level of the answer becomes the first heading level of the template, or the
    /// one below the heading it starts with, when that one fills the title box of the template, see
    /// WordHeadingLevels. They are read from the answer alone: the sources below it always start
    /// with a heading of the first level.
    /// </remarks>
    /// <param name="documentTemplate">The template.</param>
    /// <param name="content">The content to export, as it came.</param>
    /// <param name="markdownText">The text to export, with the sources and the notice that AI generated it.</param>
    /// <param name="targetPath">The file the user chose.</param>
    /// <param name="wordContent">The text to export, split into its blocks, as the AI task read it, with the notice apart; null without a plan.</param>
    /// <param name="filling">What goes where, see DocumentTemplateFillingService; null to write the text into the placeholder of the content of a prepared template, or in place of the sample text of any other, whose placeholders are filled before.</param>
    /// <param name="holdsPlaceholderOfTheContent">Whether a placeholder of AI Studio takes the content, so that the content goes there when the plan cannot fill the template.</param>
    /// <param name="formulas">The Word formulas of the text and of what the AI task wrote.</param>
    /// <param name="token">Tells that the user canceled the export.</param>
    /// <exception cref="OperationCanceledException">The user canceled the export; the target then holds nothing of it.</exception>
    private static async Task<bool> WriteIntoTemplateAsync(DocumentTemplate documentTemplate, IContent content, string markdownText, string targetPath, WordContent? wordContent, WordTemplateFilling? filling, bool holdsPlaceholderOfTheContent, WordFormulas formulas, CancellationToken token)
    {
        try
        {
            var headingLevels = content.TryGetMarkdownText(out var answer) ? MarkdownWordConverter.HeadingLevelsOf(answer.RemoveTextNotMeantForUser()) : WordHeadingLevels.AS_THEY_ARE;
            WordFillResult? result = null;
            bool isWritten;
            if (wordContent is not null && filling is not null)
            {
                result = await WordDocumentFile.CreateAsync(documentTemplate.FilePath, targetPath, wordContent, filling, headingLevels, LOGGER, token, formulas);
                isWritten = result.Outcome is not WordFillOutcome.TEMPLATE_CHANGED_MEANWHILE;
            }
            else
                isWritten = await WordDocumentFile.CreateAsync(documentTemplate.FilePath, targetPath, markdownText, headingLevels, LOGGER, token, PlaceholderOptions(), formulas);

            if (!isWritten)
            {
                LOGGER.LogWarning("The document template '{DocumentTemplateName}' at '{FilePath}' changed while the export was written into it.", documentTemplate.Name, documentTemplate.FilePath);
                return false;
            }

            if (result is { Outcome: not WordFillOutcome.FILLED and var notFilled })
                await TellWhyNotFilledAsync(documentTemplate, OutcomeMessageOf(notFilled, documentTemplate.Name, holdsPlaceholderOfTheContent));

            // The log names only how many, since the content may be confidential; the writer logged the places whose value the document lacks:
            if (wordContent is not null && result is not null)
            {
                if (result.OmittedBlocks.Count > 0)
                    LOGGER.LogInformation("The AI left {Count} blocks of the content out of the document template '{DocumentTemplateName}'.", result.OmittedBlocks.Count, documentTemplate.Name);

                foreach (var notice in NoticesOf(documentTemplate.Name, wordContent, result))
                    await MessageBus.INSTANCE.SendWarning(new(AppIcons.DOCUMENT_TEMPLATE, notice));
            }

            LOGGER.LogInformation("Exporting into the document template '{DocumentTemplateName}' succeeded.", documentTemplate.Name);
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            LOGGER.LogError(e, "Exporting into the document template '{DocumentTemplateName}' at '{FilePath}' failed.", documentTemplate.Name, documentTemplate.FilePath);
            return false;
        }
    }
}