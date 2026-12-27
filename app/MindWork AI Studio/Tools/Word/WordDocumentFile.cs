using System.Collections.ObjectModel;
using System.Globalization;

using AIStudio.Tools.DocumentSegments;
using AIStudio.Tools.OpenXml;

using DocumentFormat.OpenXml.Packaging;

namespace AIStudio.Tools.Word;

/// <summary>
/// Creates a Word document from a template and a Markdown text.
/// </summary>
/// <remarks>
/// The writer edits a PackageSkeleton of the template, which holds only its XML. The skeleton then writes the document
/// into a StagedDocument, with the pictures of the template streamed through, and only the complete document is
/// streamed into the file the user chose, see TargetFile. Neither the template nor its pictures come into memory as a
/// whole on the way, nor into the temporary folder of the system, which lives in memory on many Linux systems. The XML
/// of the template does, as the DOM of the SDK, so a template whose XML would not fit into the memory of this computer
/// is refused before, see DocumentMemoryBudget.
/// </remarks>
internal static class WordDocumentFile
{
    /// <summary>
    /// Writes the Markdown into the skeleton of the template, and the document into the target.
    /// </summary>
    /// <remarks>
    /// Throws when the template cannot be read or is no Word document, and when the target cannot
    /// be written, e.g., because Word shows it; the caller decides what the user hears about it.
    /// </remarks>
    /// <param name="templatePath">The path of the template, a .docx or a .dotx.</param>
    /// <param name="targetPath">The path of the file the user chose. It may exist; the save dialog asked about overwriting it.</param>
    /// <param name="markdown">The Markdown text to write.</param>
    /// <param name="headingLevels">The heading levels of the Markdown which become the first heading
    /// level of the template, see MarkdownWordConverter.HeadingLevelsOf.</param>
    /// <param name="logger">Where to report a staged file which cannot be removed.</param>
    /// <param name="token">The cancellation token.</param>
    /// <param name="placeholders">What filling the placeholders of a prepared template needs, see WordPlaceholderFallback; null to write the Markdown in place of the body of every template.</param>
    /// <param name="formulas">The Word formulas of the Markdown; null to leave all of its formulas LaTeX.</param>
    /// <returns>Whether the document was written; false when the template changed meanwhile, e.g., because Word saved it.</returns>
    /// <exception cref="DocumentTooLargeException">The XML of the template would not fit into the memory of this computer.</exception>
    /// <exception cref="ArgumentException">The target is the file of the template itself, see IsTheTemplate.</exception>
    public static Task<bool> CreateAsync(string templatePath, string targetPath, string markdown, WordHeadingLevels headingLevels, ILogger logger, CancellationToken token, WordPlaceholderFallbackOptions? placeholders = null, WordFormulas? formulas = null) =>
        CreateAsync(templatePath, targetPath, markdown, headingLevels, MaxTemplateXmlSize, logger, token, placeholders, formulas);

    /// <summary>
    /// Writes the Markdown into the skeleton of the template, and the document into the target, when the XML of the
    /// template takes no more than the given size.
    /// </summary>
    /// <param name="templatePath">The path of the template, a .docx or a .dotx.</param>
    /// <param name="targetPath">The path of the file the user chose. It may exist; the save dialog asked about overwriting it.</param>
    /// <param name="markdown">The Markdown text to write.</param>
    /// <param name="headingLevels">The heading levels of the Markdown which become the first heading level of the template.</param>
    /// <param name="maxXmlSize">The size of the largest XML of a template to write into, in bytes, see MaxTemplateXmlSize.</param>
    /// <param name="logger">Where to report a staged file which cannot be removed.</param>
    /// <param name="token">The cancellation token.</param>
    /// <param name="placeholders">What filling the placeholders of a prepared template needs, see WordPlaceholderFallback; null to write the Markdown in place of the body of every template.</param>
    /// <param name="formulas">The Word formulas of the Markdown; null to leave all of its formulas LaTeX.</param>
    /// <returns>Whether the document was written; false when the template changed meanwhile, e.g., because Word saved it.</returns>
    /// <exception cref="DocumentTooLargeException">The XML of the template is larger than maxXmlSize.</exception>
    /// <exception cref="ArgumentException">The target is the file of the template itself, see IsTheTemplate.</exception>
    public static async Task<bool> CreateAsync(string templatePath, string targetPath, string markdown, WordHeadingLevels headingLevels, long maxXmlSize, ILogger logger, CancellationToken token, WordPlaceholderFallbackOptions? placeholders = null, WordFormulas? formulas = null)
    {
        RefuseTheTemplateAsTarget(templatePath, targetPath);

        // The Open XML SDK works synchronously, so it runs off the thread of the UI, and so does every step through a whole file:
        using var skeleton = await Task.Run(() =>
        {
            PackageSkeleton.RefuseTooLargeXml(templatePath, maxXmlSize);
            return PackageSkeleton.Create(templatePath, ".docx", logger, token);
        }, token);
        using var document = StagedDocument.Create(".docx", logger);
        if (!await Task.Run(() => TryWriteWithoutPlan(templatePath, skeleton, WordContent.Of(markdown), headingLevels, placeholders, formulas ?? WordFormulas.NONE, document, logger, token), token))
            return false;

        await document.WriteIntoAsync(targetPath, token);
        return true;
    }

    /// <summary>
    /// Fills the skeleton of the template with the content as a plan says, and writes the document into the target.
    /// </summary>
    /// <remarks>
    /// When the template is no longer the file the plan was made for, or no longer fits its analysis, or the content
    /// would go where AI Studio cannot write, the content replaces the body of the template instead, as without a plan.
    /// That happens in a new skeleton, since the SDK saves a document as it is when it closes. The file is compared
    /// after the first skeleton came about, so that a change in between ends up on the safe side. The outcome tells
    /// why, so that the caller can tell the user. Throws as the overload without a plan does. A filled template lacks
    /// the blocks of the content which the plan leaves out and the values which AI Studio cannot write, and the result
    /// names them, so that the user hears about them as well.
    /// </remarks>
    /// <param name="templatePath">The path of the template, a .docx or a .dotx.</param>
    /// <param name="targetPath">The path of the file the user chose. It may exist; the save dialog asked about overwriting it.</param>
    /// <param name="content">The content to write.</param>
    /// <param name="filling">What goes where, see WordTemplateFilling.</param>
    /// <param name="headingLevels">The heading levels of the content which become the first heading level of the template.</param>
    /// <param name="logger">Where to report slots whose value the document lacks, why the plan did not fit, and a staged file which cannot be removed.</param>
    /// <param name="token">The cancellation token.</param>
    /// <param name="formulas">The Word formulas of the content and of what the AI task wrote; null to leave all formulas LaTeX.</param>
    /// <returns>How the export ended, with what the document lacks of the plan; TEMPLATE_CHANGED_MEANWHILE when nothing was written.</returns>
    /// <exception cref="DocumentTooLargeException">The XML of the template would not fit into the memory of this computer.</exception>
    /// <exception cref="ArgumentException">The target is the file of the template itself, see IsTheTemplate.</exception>
    public static async Task<WordFillResult> CreateAsync(string templatePath, string targetPath, WordContent content, WordTemplateFilling filling, WordHeadingLevels headingLevels, ILogger logger, CancellationToken token, WordFormulas? formulas = null)
    {
        RefuseTheTemplateAsTarget(templatePath, targetPath);

        // The Open XML SDK works synchronously, so it runs off the thread of the UI, and so does every step through a whole file:
        var maxXmlSize = MaxTemplateXmlSize;
        var wordFormulas = formulas ?? WordFormulas.NONE;
        using var skeleton = await Task.Run(() =>
        {
            PackageSkeleton.RefuseTooLargeXml(templatePath, maxXmlSize);
            return PackageSkeleton.Create(templatePath, ".docx", logger, token);
        }, token);
        using var document = StagedDocument.Create(".docx", logger);

        // Somebody may have changed the template while the AI planned, e.g., added a paragraph before its sample text, which
        // would move every region of the plan by a block although no slot changed:
        WordFillResult result;
        if (filling.FileHash is { } plannedHash && await FileContentHash.ComputeAsync(templatePath, token) != plannedHash)
        {
            logger.LogWarning("The Word template changed since the AI planned how to fill it, so AI Studio wrote the content in place of its body.");
            result = WordFillResult.Of(WordFillOutcome.TEMPLATE_DIFFERS_FROM_ANALYSIS);
        }
        else
            result = await Task.Run(() => TryFill(skeleton, content, filling, headingLevels, wordFormulas, logger), token);

        bool isWritten;
        if (result.Outcome is WordFillOutcome.FILLED)
            isWritten = await Task.Run(() => skeleton.TryWriteDocument([], ReadOnlyDictionary<string, string>.Empty, document.FilePath, token), token);
        else
        {
            var placeholders = new WordPlaceholderFallbackOptions(filling.UnfilledFields, filling.Culture, DateOnly.FromDateTime(DateTime.Now));
            using var freshSkeleton = await Task.Run(() => PackageSkeleton.Create(templatePath, ".docx", logger, token), token);
            isWritten = await Task.Run(() => TryWriteWithoutPlan(templatePath, freshSkeleton, content, headingLevels, placeholders, wordFormulas, document, logger, token), token);
        }

        if (!isWritten)
            return WordFillResult.Of(WordFillOutcome.TEMPLATE_CHANGED_MEANWHILE);

        await document.WriteIntoAsync(targetPath, token);
        return result;
    }

    /// <summary>
    /// Determines whether a target is the file of the template itself.
    /// </summary>
    /// <remarks>
    /// The document replaces its target as a whole, so the template would be lost, e.g., when the user picks it in the
    /// save dialog by mistake. FilePathComparer tells the paths apart as the file system does. Another path to the same
    /// file, e.g., through a link or through the document portal of a Flatpak, stays unnoticed.
    /// </remarks>
    /// <param name="templatePath">The path of the template.</param>
    /// <param name="targetPath">The path of the file the user chose.</param>
    public static bool IsTheTemplate(string templatePath, string targetPath) => FilePathComparer.INSTANCE.Equals(templatePath, targetPath);

    /// <summary>
    /// Throws when the target is the file of the template itself, see IsTheTemplate. The callers tell the user before.
    /// </summary>
    private static void RefuseTheTemplateAsTarget(string templatePath, string targetPath)
    {
        if (IsTheTemplate(templatePath, targetPath))
            throw new ArgumentException("The target is the file of the template itself, which the document would replace.", nameof(targetPath));
    }

    /// <summary>
    /// Writes the content into a skeleton without a plan of the AI task, and the document into the staged file.
    /// </summary>
    /// <remarks>
    /// A template prepared with placeholders keeps its structure: the content goes into its placeholder of the content,
    /// see WordPlaceholderFallback. Any other template, and one whose placeholders the filler refuses, gets the content in
    /// place of its body, the latter in a new skeleton, since the filler may have opened the first one for editing. A
    /// template whose placeholders leave the content open gets them filled first, e.g., the date in its header.
    /// </remarks>
    /// <returns>Whether the document was written; false when the template changed meanwhile.</returns>
    private static bool TryWriteWithoutPlan(string templatePath, PackageSkeleton skeleton, WordContent content, WordHeadingLevels headingLevels, WordPlaceholderFallbackOptions? placeholders, WordFormulas formulas, StagedDocument document, ILogger logger, CancellationToken token)
    {
        if (placeholders is not null)
        {
            var outcome = TryFillPlaceholders(skeleton, content, headingLevels, placeholders, formulas, logger);
            if (outcome is WordFillOutcome.FILLED)
                return skeleton.TryWriteDocument([], ReadOnlyDictionary<string, string>.Empty, document.FilePath, token);

            if (outcome is not null)
            {
                using var freshSkeleton = PackageSkeleton.Create(templatePath, ".docx", logger, token);
                return TryWrite(freshSkeleton, content.Markdown, headingLevels, formulas, document, token);
            }
        }

        return TryWrite(skeleton, content.Markdown, headingLevels, formulas, document, token);
    }

    /// <summary>
    /// Fills the placeholders of a prepared template in its skeleton without the AI task.
    /// </summary>
    /// <remarks>
    /// A template without a placeholder which takes the content gets its other placeholders filled all the same, e.g.,
    /// the date in a header, see WordPlaceholderFallback.ValuesOf. The content then takes the place of its body in the
    /// same skeleton, so that no text of the content which looks like a placeholder becomes one.
    /// </remarks>
    /// <returns>FILLED, or why the filler refused; null for a template without a placeholder which takes the content,
    /// whose skeleton holds its filled placeholders then, if it has any.</returns>
    private static WordFillOutcome? TryFillPlaceholders(PackageSkeleton skeleton, WordContent content, WordHeadingLevels headingLevels, WordPlaceholderFallbackOptions options, WordFormulas formulas, ILogger logger)
    {
        try
        {
            using var skeletonFile = skeleton.OpenForEditing();
            WordTemplateFilling filling;
            using (var document = WordprocessingDocument.Open(skeletonFile, true, new OpenSettings { AutoSave = false }))
            {
                var reading = WordTemplateOutlineReader.Read(document);
                var culture = CultureOf(reading.Outline.Language, options.Culture);
                var layout = WordPlaceholderLayout.Of(reading.Outline);
                if (WordPlaceholderFallback.PlanOf(layout, content.Blocks.Count, options.Today, culture) is not { } plan)
                {
                    if (layout.HoldsPlaceholders)
                        FillValues(document, reading.Map, layout, content.Markdown, headingLevels, options, culture, logger);

                    return null;
                }

                filling = new WordTemplateFilling(plan, reading.Map.Fingerprints, options.UnfilledFields, culture);
            }

            skeletonFile.Position = 0;
            var outcome = WordTemplateFiller.Fill(skeletonFile, content, filling, headingLevels, logger, formulas).Outcome;
            if (outcome is not WordFillOutcome.FILLED)
                logger.LogWarning("AI Studio did not fill the placeholders of the Word template, but wrote the content in place of its body ({Outcome}).", outcome);

            return outcome;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogWarning(e, "AI Studio could not fill the placeholders of the Word template, so it wrote the content in place of its body.");
            return WordFillOutcome.TEMPLATE_NOT_SUPPORTED;
        }
    }

    /// <summary>
    /// Fills the placeholders of a template whose body the content replaces afterward, and saves the document.
    /// </summary>
    /// <remarks>
    /// The running heads show the headings where the writer puts them, see WordDocumentWriter.RunningHeadsOf. Nothing
    /// is saved when a step throws, since the document is opened without saving on its own.
    /// </remarks>
    /// <param name="document">The template, opened for editing without saving on its own.</param>
    /// <param name="map">Where the placeholders lie in this document, read from it before any change.</param>
    /// <param name="layout">Where the placeholders of the template can take what an export brings.</param>
    /// <param name="markdown">The Markdown text which takes the place of the body afterward.</param>
    /// <param name="headingLevels">The heading levels of the Markdown.</param>
    /// <param name="options">What filling the placeholders needs.</param>
    /// <param name="culture">The culture of the language of the template, for the date.</param>
    /// <param name="logger">Where to report placeholders which stay as they are.</param>
    private static void FillValues(WordprocessingDocument document, WordTemplateMap map, WordPlaceholderLayout layout, string markdown, WordHeadingLevels headingLevels, WordPlaceholderFallbackOptions options, CultureInfo culture, ILogger logger)
    {
        var runningHeads = WordDocumentWriter.RunningHeadsOf(document, markdown, headingLevels);
        var unsupported = WordTemplateFiller.FillSlots(document, map, WordPlaceholderFallback.ValuesOf(layout, options.Today, culture), options.UnfilledFields, culture, runningHeads);
        if (unsupported.Count > 0)
            logger.LogWarning("The export left {Count} placeholders of the Word template as they are, because the template marks them in a way AI Studio cannot fill: {Slots}", unsupported.Count, string.Join(", ", unsupported));

        document.Save();
    }

    /// <summary>
    /// Returns the culture of the language a template states, or else the given one.
    /// </summary>
    private static CultureInfo CultureOf(string? languageTag, CultureInfo fallback)
    {
        if (string.IsNullOrWhiteSpace(languageTag))
            return fallback;

        try
        {
            return CultureInfo.GetCultureInfo(languageTag.Trim());
        }
        catch (CultureNotFoundException)
        {
            return fallback;
        }
    }

    /// <summary>
    /// Fills the skeleton of a template as a plan says.
    /// </summary>
    /// <returns>FILLED with what the document lacks of the plan, or why the skeleton is of no use for the document.</returns>
    private static WordFillResult TryFill(PackageSkeleton skeleton, WordContent content, WordTemplateFilling filling, WordHeadingLevels headingLevels, WordFormulas formulas, ILogger logger)
    {
        try
        {
            using var skeletonFile = skeleton.OpenForEditing();
            var result = WordTemplateFiller.Fill(skeletonFile, content, filling, headingLevels, logger, formulas);
            if (result.Outcome is not WordFillOutcome.FILLED)
                logger.LogWarning("AI Studio did not fill the Word template, but wrote the content in place of its body ({Outcome}).", result.Outcome);

            return result;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Writing the content in place of the body still gives the user a document:
            logger.LogWarning(e, "AI Studio could not fill the Word template, so it wrote the content in place of its body.");
            return WordFillResult.Of(WordFillOutcome.TEMPLATE_NOT_SUPPORTED);
        }
    }

    /// <summary>
    /// Writes the Markdown in place of the body of a skeleton, and the document into the staged file.
    /// </summary>
    /// <returns>Whether the document was written; false when the template changed meanwhile.</returns>
    private static bool TryWrite(PackageSkeleton skeleton, string markdown, WordHeadingLevels headingLevels, WordFormulas formulas, StagedDocument document, CancellationToken token)
    {
        using (var skeletonFile = skeleton.OpenForEditing())
            WordDocumentWriter.Write(skeletonFile, markdown, headingLevels, formulas);

        return skeleton.TryWriteDocument([], ReadOnlyDictionary<string, string>.Empty, document.FilePath, token);
    }

    /// <summary>
    /// Reads the outline of a Word template: the places an export may fill, the blocks of its body, and its sections.
    /// </summary>
    /// <remarks>
    /// Like the writer, the reader works on a PackageSkeleton of the template, which holds only its XML, and changes
    /// nothing. The document is closed when the method returns, so of the map, only the fingerprints are of use.
    /// </remarks>
    /// <param name="templatePath">The path of the template.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The outline, and the map of the closed document.</returns>
    /// <exception cref="DocumentTooLargeException">When the XML of the template takes more memory than this computer can spare.</exception>
    public static async Task<WordTemplateReading> ReadOutlineAsync(string templatePath, ILogger logger, CancellationToken token)
    {
        // The Open XML SDK works synchronously, so it runs off the thread of the UI:
        using var skeleton = await Task.Run(() =>
        {
            PackageSkeleton.RefuseTooLargeXml(templatePath, MaxTemplateXmlSize);
            return PackageSkeleton.Create(templatePath, ".docx", logger, token);
        }, token);

        return await Task.Run(() =>
        {
            using var skeletonFile = skeleton.OpenForEditing();
            using var document = WordprocessingDocument.Open(skeletonFile, true, new OpenSettings { AutoSave = false });
            return WordTemplateOutlineReader.Read(document);
        }, token);
    }

    /// <summary>
    /// The size of the largest XML of a template which AI Studio writes into on this computer, in bytes, see
    /// PackageSkeleton.XmlSizeOf.
    /// </summary>
    public static long MaxTemplateXmlSize => DocumentMemoryBudget.MaxTextSize(DocumentMemoryBudget.OPEN_XML_MEMORY_FACTOR);
}