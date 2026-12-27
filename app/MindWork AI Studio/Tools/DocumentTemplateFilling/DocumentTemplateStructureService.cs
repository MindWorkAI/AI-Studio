using AIStudio.AIOperations;
using AIStudio.AIOperations.DocumentStructureAnalysis;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Security;
using AIStudio.Tools.Word;

namespace AIStudio.Tools.DocumentTemplateFilling;

/// <summary>
/// Finds out what the places and parts of a Word template mean, once per template file.
/// </summary>
/// <remarks>
/// The service reads the outline of the template. A template prepared with placeholders of AI Studio which tell where
/// the content goes needs no analysis: its placeholders tell what its places mean, see PlaceholderStructure. For any
/// other template, the service filters the texts of the outline for prompt injections and takes the stored analysis of
/// the file when it still fits. Otherwise the AI task analyzes the outline, and the service keeps the result, see
/// DocumentTemplateAnalysisStore, once the texts which the AI wrote passed the filter as well. A template whose placeholders take only values is analyzed for the rest, and its
/// placeholders join the result of the analysis, stored or new. The service keeps nothing of a call itself, so one
/// instance serves every export at once.
/// </remarks>
public sealed class DocumentTemplateStructureService(SettingsManager settingsManager, AIOperationProviderResolver providerResolver, IAIOperation<DocumentStructureAnalysisRequest, DocumentStructureAnalysisResult> operation, PromptInjectionGuardService guardService, ILogger<DocumentTemplateStructureService> logger)
{
    /// <summary>
    /// The providers which may analyze a template, besides the one of the AI task: the one which the chat or
    /// assistant of the content to export uses, then the app-wide default.
    /// </summary>
    /// <remarks>
    /// The minimum confidence of the AI task applies to all of them, since templates of organizations may be
    /// confidential themselves. The analysis sends nothing of the content, so the content restricts no provider.
    /// </remarks>
    /// <param name="sourceProviderId">The ID of the provider which the chat or assistant of the content to export uses, see DocumentExportSource.ProviderId; null or empty for none.</param>
    /// <param name="settingsManager">The settings.</param>
    /// <returns>The options.</returns>
    public static AIOperationProviderOptions GetProviderOptions(string? sourceProviderId, SettingsManager settingsManager) => new()
    {
        FallbackProviderIds = [sourceProviderId, settingsManager.AppDefaultProviderId],
        OwnMinimumConfidenceAppliesToFallbacks = true,
    };

    /// <summary>
    /// Chooses the provider which would analyze a template, without analyzing anything.
    /// </summary>
    /// <param name="sourceProviderId">The ID of the provider which the chat or assistant of the content to export uses, see DocumentExportSource.ProviderId; null or empty for none.</param>
    /// <returns>The provider, or that there is none.</returns>
    public AIOperationProviderChoice PreviewProvider(string? sourceProviderId) => providerResolver.Preview(DocumentStructureAnalysisOperation.GetProviderSettings(settingsManager), ConfidenceLevel.NONE, GetProviderOptions(sourceProviderId, settingsManager));

    /// <summary>
    /// Reads and analyzes a Word template, or takes the stored analysis of its file.
    /// </summary>
    /// <param name="templatePath">The path of the template.</param>
    /// <param name="sourceProviderId">The ID of the provider which the chat or assistant of the content to export uses, see DocumentExportSource.ProviderId; null or empty for none.</param>
    /// <param name="promptInjectionScope">The action of the export, which reports what the filter removed from the template.</param>
    /// <param name="token">The cancellation token.</param>
    /// <param name="progress">Learns when the AI analyzes the template, which takes a while; null for nobody.</param>
    /// <returns>The outline and the analysis, or why there is none.</returns>
    public async Task<DocumentTemplateAnalysisResult> AnalyzeAsync(string templatePath, string? sourceProviderId, PromptInjectionReportingScope promptInjectionScope, CancellationToken token, IProgress<DocumentTemplateFillingStep>? progress = null)
    {
        string fileHash;
        WordTemplateReading reading;
        try
        {
            fileHash = await FileContentHash.ComputeAsync(templatePath, token);
            reading = await WordDocumentFile.ReadOutlineAsync(templatePath, logger, token);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "The document template '{TemplatePath}' cannot be read for its analysis.", templatePath);
            return DocumentTemplateAnalysisResult.Failed(DocumentTemplateAnalysisIssue.TEMPLATE_UNREADABLE);
        }

        var fingerprints = reading.Map.Fingerprints;
        var placeholders = PlaceholderStructure.Of(reading.Outline);
        if (placeholders.Issues.Count > 0)
            logger.LogWarning("The document template '{TemplatePath}' holds {Count} placeholders which AI Studio cannot fill: {Issues}", templatePath, placeholders.Issues.Count, string.Join(", ", placeholders.Issues.Select(issue => $"{issue.Name} ({issue.Kind})")));

        // A prepared template needs no model to tell what its places mean, and none of its texts reaches a model, so its
        // outline needs no filter, and there is nothing to store:
        if (placeholders is { Structure: { } prepared, PlacesTheContent: true })
            return new(reading.Outline, new DocumentTemplateAnalysis
            {
                Version = WordTemplateOutline.VERSION,
                LastUsed = DateTimeOffset.UtcNow,
                Fingerprints = fingerprints.ToDictionary(StringComparer.Ordinal),
                Structure = prepared,
            }, DocumentTemplateAnalysisIssue.NONE, placeholders.HoldsPlaceholderOfTheContent, IsPrepared: true, FileHash: fileHash);

        // The analysis would see only the beginning of a long template, and the sample text of the rest would stay in
        // every document:
        if (reading.Outline.OmittedBlocks is { } omitted)
        {
            logger.LogWarning("The document template '{TemplatePath}' has {Count} blocks, more than its analysis sees.", templatePath, reading.Outline.Blocks.Count + omitted);
            return DocumentTemplateAnalysisResult.Failed(DocumentTemplateAnalysisIssue.TEMPLATE_TOO_LONG);
        }

        // The analysis of a partly prepared template finds out what the rest of it means, and the store keeps only that,
        // since its placeholders come fresh from the template with every export:
        var outline = reading.Outline;
        await this.FilterAsync(TextsOf(outline), PromptInjectionSource.FileContent(templatePath), promptInjectionScope);
        var forAnalysis = placeholders.Structure is { } partly ? PlaceholderStructure.ForAnalysis(outline, partly) : outline;
        var dataDirectory = SettingsManager.DataDirectory;
        if (!string.IsNullOrWhiteSpace(dataDirectory) && await DocumentTemplateAnalysisStore.TryLoadAsync(dataDirectory, fileHash, fingerprints, DateTimeOffset.UtcNow, logger, token) is { } stored)
        {
            if (placeholders.Structure is null)
                return new(outline, stored, DocumentTemplateAnalysisIssue.NONE, FileHash: fileHash);

            if (PlaceholderStructure.Fits(stored.Structure, forAnalysis))
                return new(outline, stored with { Structure = PlaceholderStructure.Merge(stored.Structure, placeholders.Structure, outline) }, DocumentTemplateAnalysisIssue.NONE, FileHash: fileHash);

            logger.LogInformation("The stored analysis of the document template '{TemplatePath}' no longer fits its placeholders, so the AI analyzes it again.", templatePath);
        }

        var request = new DocumentStructureAnalysisRequest(forAnalysis, ConfidenceLevel.NONE);
        var choice = providerResolver.Resolve(operation, request, DocumentStructureAnalysisOperation.GetProviderSettings(settingsManager), GetProviderOptions(sourceProviderId, settingsManager));
        if (!choice.HasProvider)
            return DocumentTemplateAnalysisResult.Failed(DocumentTemplateAnalysisIssue.NO_PROVIDER, outline);

        progress?.Report(DocumentTemplateFillingStep.ANALYZING_TEMPLATE);
        var result = await operation.RunAsync(request, new AIOperationContext(choice.Provider), token);
        if (!result.IsAnswered || result.Structure is null)
            return DocumentTemplateAnalysisResult.Failed(DocumentTemplateAnalysisIssue.NO_USABLE_ANSWER, outline);

        // What the AI wrote goes to the AI task which fills the template, and may repeat instructions of the template:
        await this.FilterAsync(TextsOf(result.Structure), PromptInjectionSource.ModelAnswer(Path.GetFileName(templatePath)), promptInjectionScope);

        var now = DateTimeOffset.UtcNow;
        var analysis = new DocumentTemplateAnalysis
        {
            Version = WordTemplateOutline.VERSION,
            LastUsed = now,
            Fingerprints = fingerprints.ToDictionary(StringComparer.Ordinal),
            Structure = result.Structure,
        };

        if (!string.IsNullOrWhiteSpace(dataDirectory))
        {
            await DocumentTemplateAnalysisStore.SaveAsync(dataDirectory, fileHash, analysis, logger, token);
            await DocumentTemplateAnalysisStore.RemoveUnusedAsync(dataDirectory, now, logger, token);
        }

        return placeholders.Structure is { } ofTemplate
            ? new(outline, analysis with { Structure = PlaceholderStructure.Merge(analysis.Structure, ofTemplate, outline) }, DocumentTemplateAnalysisIssue.NONE, FileHash: fileHash)
            : new(outline, analysis, DocumentTemplateAnalysisIssue.NONE, FileHash: fileHash);
    }

    /// <summary>
    /// Forgets the stored analysis of a Word template, so that the next export analyzes it again.
    /// </summary>
    /// <param name="templatePath">The path of the template.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>Whether there was an analysis to forget; false as well when the file cannot be read or is gone.</returns>
    public async Task<bool> ForgetAsync(string templatePath, CancellationToken token)
    {
        // The file of a template which is gone tells no analysis; the cleanup removes it once nobody used it for long:
        if (SettingsManager.DataDirectory is not { Length: > 0 } dataDirectory || !File.Exists(templatePath))
            return false;

        try
        {
            return DocumentTemplateAnalysisStore.Forget(dataDirectory, await FileContentHash.ComputeAsync(templatePath, token));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "The analysis of the document template '{TemplatePath}' cannot be forgotten.", templatePath);
            return false;
        }
    }

    /// <summary>
    /// Forgets the stored analysis of a document template which the user deleted, unless another one still uses its file.
    /// </summary>
    /// <remarks>
    /// The analysis belongs to the content of the file, not to the template, so a copy of the file with another path
    /// loses it as well and gets analyzed again at its next export. Analyses of templates which go otherwise, e.g.,
    /// with a configuration plugin, stay until nobody used them for DocumentTemplateAnalysisStore.UNUSED_DAYS days.
    /// </remarks>
    /// <param name="deleted">The document template which the user deleted.</param>
    /// <param name="remaining">The document templates which stay.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>Whether there was an analysis to forget.</returns>
    public async Task<bool> ForgetDeletedAsync(DocumentTemplate deleted, IEnumerable<DocumentTemplate> remaining, CancellationToken token) =>
        LosesItsAnalysis(deleted, remaining) && await this.ForgetAsync(deleted.FilePath, token);

    /// <summary>
    /// Whether deleting a document template leaves its analysis of no use: it is a Word template, which an export
    /// analyzes, and no other document template uses its file.
    /// </summary>
    /// <param name="deleted">The document template which the user deleted.</param>
    /// <param name="remaining">The document templates which stay, those of an organization among them.</param>
    /// <returns>Whether the analysis of its file may go.</returns>
    internal static bool LosesItsAnalysis(DocumentTemplate deleted, IEnumerable<DocumentTemplate> remaining) =>
        deleted.Serves(FileTypes.MS_WORD_TEMPLATE) && !remaining.Any(template => FilePathComparer.INSTANCE.Equals(template.FilePath, deleted.FilePath));

    /// <summary>
    /// Filters texts for prompt injections, in one request, and puts their filtered forms back.
    /// </summary>
    /// <param name="texts">The texts, and where they go back.</param>
    /// <param name="source">Where the texts come from: the template, or the AI which analyzed it.</param>
    /// <param name="promptInjectionScope">The action of the export, which reports what the filter removed.</param>
    private async Task FilterAsync(IReadOnlyList<FilteredText> texts, PromptInjectionSource source, PromptInjectionReportingScope promptInjectionScope)
    {
        if (texts.Count is 0)
            return;

        var filtered = await guardService.SanitizeAsync(texts.Select(text => new PromptInjectionText(text.Text, source)).ToList(), promptInjectionScope);
        for (var index = 0; index < texts.Count && index < filtered.Count; index++)
            texts[index].Write(filtered[index]);
    }

    /// <summary>
    /// Returns every text of an outline which comes from the template, and how to put its filtered form back.
    /// </summary>
    /// <remarks>
    /// The template may carry instructions of somebody else, which would reach the AI task that analyzes it.
    /// </remarks>
    /// <param name="outline">The outline.</param>
    internal static List<FilteredText> TextsOf(WordTemplateOutline outline)
    {
        var texts = new List<FilteredText>();
        Add(texts, outline.Language, text => outline.Language = text);
        foreach (var slot in outline.Slots)
        {
            Add(texts, slot.Style, text => slot.Style = text);
            Add(texts, slot.Sample, text => slot.Sample = text);
            Add(texts, slot.Name, text => slot.Name = text);
            Add(texts, slot.Hint, text => slot.Hint = text);
            AddAll(texts, slot.Choices);
            AddAll(texts, slot.Labels);
        }

        foreach (var block in outline.Blocks)
        {
            Add(texts, block.Style, text => block.Style = text);
            Add(texts, block.Preview, text => block.Preview = text);
            if (block.Table is not { } table)
                continue;

            AddAll(texts, table.ColumnLabels);
            foreach (var row in table.Rows.Concat(table.LastRows ?? []))
                AddAll(texts, row);
        }

        foreach (var section in outline.Sections)
            AddAll(texts, section.ColumnLabels);

        return texts;
    }

    /// <summary>
    /// Returns every text which the AI wrote into an analysis, and how to put its filtered form back: the kind of the
    /// document, and what the slots, the regions, and their columns hold.
    /// </summary>
    /// <remarks>
    /// The AI task which fills the template reads these texts. The AI which wrote them read the texts of the template
    /// and may repeat instructions hidden there, so they pass the filter before the store keeps them. The language is
    /// no such text, since the analysis takes only a language tag.
    /// </remarks>
    /// <param name="structure">The analysis.</param>
    internal static List<FilteredText> TextsOf(DocumentStructure structure)
    {
        var texts = new List<FilteredText>();
        Add(texts, structure.DocumentKind, text => structure.DocumentKind = text);
        foreach (var slot in structure.Slots)
            Add(texts, slot.Meaning, text => slot.Meaning = text);

        foreach (var region in structure.Regions)
        {
            Add(texts, region.Meaning, text => region.Meaning = text);
            AddAll(texts, region.Columns);
        }

        return texts;
    }

    private static void Add(List<FilteredText> texts, string? text, Action<string> write)
    {
        if (!string.IsNullOrWhiteSpace(text))
            texts.Add(new FilteredText(text, write));
    }

    private static void AddAll(List<FilteredText> texts, List<string>? list)
    {
        for (var index = 0; list is not null && index < list.Count; index++)
        {
            var position = index;
            Add(texts, list[position], text => list[position] = text);
        }
    }

    /// <summary>
    /// A text which reaches a model, and how to put its filtered form back.
    /// </summary>
    internal sealed record FilteredText(string Text, Action<string> Write);
}