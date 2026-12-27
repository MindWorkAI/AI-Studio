using AIStudio.AIOperations;
using AIStudio.AIOperations.DocumentStructureAnalysis;
using AIStudio.AIOperations.DocumentTemplateFilling;
using AIStudio.Chat;
using AIStudio.Settings;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Security;
using AIStudio.Tools.Word;

namespace AIStudio.Tools.DocumentTemplateFilling;

/// <summary>
/// Fills Word templates with the content of an export, through the AI task which decides what goes where.
/// </summary>
/// <remarks>
/// The service prepares what the writer needs, see WordTemplateFilling: it has the template analyzed, or takes its
/// stored analysis, see DocumentTemplateStructureService, filters the content for prompt injections, and lets the AI
/// task place it. It keeps nothing of a call itself, so one instance serves every export at once.
/// </remarks>
public sealed class DocumentTemplateFillingService(SettingsManager settingsManager, AIOperationProviderResolver providerResolver, IAIOperation<DocumentTemplateFillingRequest, DocumentTemplateFillingResult> operation, DocumentTemplateStructureService structureService, PromptInjectionGuardService guardService, ILogger<DocumentTemplateFillingService> logger)
{
    /// <summary>
    /// The providers which may fill a template, besides the one of the AI task: the one which the chat or assistant
    /// of the content to export uses, then the app-wide default.
    /// </summary>
    /// <remarks>
    /// The minimum confidence of the AI task applies to all of them, and every one has to be allowed to see the
    /// content, as far as the restrictions say, e.g., those of the chat which wrote it, see RestrictionsOf. So without a provider of
    /// its own, the task runs with the provider the user works with there, also when the user selected it only for
    /// the export; the app-wide default steps in only when that one is gone or does not pass these checks.
    /// </remarks>
    /// <param name="sourceProviderId">The ID of the provider which the chat or assistant of the content to export uses, see DocumentExportSource.ProviderId; null or empty for none.</param>
    /// <param name="restrictions">What the content demands of every provider which sees it.</param>
    /// <param name="settingsManager">The settings.</param>
    /// <returns>The options.</returns>
    public static AIOperationProviderOptions GetProviderOptions(string? sourceProviderId, ChatRestrictions restrictions, SettingsManager settingsManager) => new()
    {
        FallbackProviderIds = [sourceProviderId, settingsManager.AppDefaultProviderId],
        OwnMinimumConfidenceAppliesToFallbacks = true,
        CheckProvider = provider => restrictions.IsLLMProviderAllowed(provider) ? AIOperationProviderIssue.NONE : AIOperationProviderIssue.NOT_ALLOWED_FOR_CONTENT,
    };

    /// <summary>
    /// What the provider which fills a template has to meet, besides the minimum confidence of the AI task: what the
    /// content demands, and the minimum confidence of the analysis, when the template has one.
    /// </summary>
    /// <remarks>
    /// The prompt of a template which the AI analyzed carries texts of the template, e.g., its labels, sample texts, and
    /// sample rows, which an organization may keep from providers below the minimum of the analysis. That holds also for
    /// a template whose placeholders take only values. The prompt of a prepared template carries only the names of its
    /// placeholders and the descriptions of the catalog, so the minimum of the analysis does not apply to it.
    /// </remarks>
    /// <param name="source">Where the content comes from.</param>
    /// <param name="analysis">What AI Studio learned about the template.</param>
    /// <param name="settingsManager">The settings.</param>
    /// <returns>The restrictions.</returns>
    internal static ChatRestrictions RestrictionsOf(DocumentExportSource source, DocumentTemplateAnalysisResult analysis, SettingsManager settingsManager) => analysis.IsPrepared
        ? source.Restrictions
        : RestrictionsOfAnalyzed(source, settingsManager);

    private static ChatRestrictions RestrictionsOfAnalyzed(DocumentExportSource source, SettingsManager settingsManager) =>
        source.Restrictions.StricterOf(ChatRestrictions.NONE with { ProviderConfidence = DocumentStructureAnalysisOperation.GetProviderSettings(settingsManager).MinimumConfidence });

    /// <summary>
    /// Chooses the provider which would see the content and fill a template whose placeholders do not tell where the
    /// content goes, without filling anything.
    /// </summary>
    /// <remarks>
    /// For whoever has to name the provider beforehand, e.g., the confirmation of a tool call.
    /// </remarks>
    /// <param name="source">Where the content comes from.</param>
    /// <returns>The provider, or that there is none.</returns>
    public AIOperationProviderChoice PreviewProvider(DocumentExportSource source)
    {
        var restrictions = RestrictionsOfAnalyzed(source, settingsManager);
        return providerResolver.Preview(DocumentTemplateFillingOperation.GetProviderSettings(settingsManager), restrictions.ProviderConfidence, GetProviderOptions(source.ProviderId, restrictions, settingsManager));
    }

    /// <summary>
    /// Chooses the provider which would analyze a template that has no stored analysis yet, without analyzing anything.
    /// </summary>
    /// <param name="source">Where the content comes from.</param>
    /// <returns>The provider, or that there is none.</returns>
    public AIOperationProviderChoice PreviewAnalysisProvider(DocumentExportSource source) => structureService.PreviewProvider(source.ProviderId);

    /// <summary>
    /// Has a Word template analyzed ahead of several exports into it, e.g., those of a batch run, so that each of them
    /// takes the stored analysis, and a template which cannot be analyzed costs nothing per export.
    /// </summary>
    /// <param name="templatePath">The path of the template.</param>
    /// <param name="source">Where the content of the exports comes from.</param>
    /// <param name="promptInjectionScope">The action of the exports, which reports what the filter removed from the template.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>Why the exports cannot fill the template; NONE when they can.</returns>
    public async Task<DocumentTemplateFillingIssue> AnalyzeAheadAsync(string templatePath, DocumentExportSource source, PromptInjectionReportingScope promptInjectionScope, CancellationToken token)
    {
        var analysis = await structureService.AnalyzeAsync(templatePath, source.ProviderId, promptInjectionScope, token);
        return analysis.IsAnalyzed ? DocumentTemplateFillingIssue.NONE : IssueOf(analysis.Issue);
    }

    /// <summary>
    /// Works out what of the content goes where in a Word template.
    /// </summary>
    /// <remarks>
    /// An error counts as no usable answer, so that every export writes the content as without the AI task then, and
    /// tells the user why, also each file of a batch run. Where the content goes then, into the placeholder of the
    /// content or in place of the sample text, the preparation tells as well.
    /// </remarks>
    /// <param name="templatePath">The path of the template.</param>
    /// <param name="content">The content to export.</param>
    /// <param name="source">Where the content comes from.</param>
    /// <param name="promptInjectionScope">The action of the export, which reports what the filter removed.</param>
    /// <param name="progress">Learns how far the preparation got; null for nobody.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>What goes where, or why the export cannot fill the template, and whether a placeholder takes the content.</returns>
    /// <exception cref="OperationCanceledException">The export was canceled.</exception>
    public async Task<DocumentTemplateFillingPreparation> PrepareAsync(string templatePath, WordContent content, DocumentExportSource source, PromptInjectionReportingScope promptInjectionScope, IProgress<DocumentTemplateFillingStep>? progress, CancellationToken token)
    {
        var holdsPlaceholderOfTheContent = false;
        try
        {
            token.ThrowIfCancellationRequested();
            progress?.Report(DocumentTemplateFillingStep.READING_TEMPLATE);
            var analysis = await structureService.AnalyzeAsync(templatePath, source.ProviderId, promptInjectionScope, token, progress);
            holdsPlaceholderOfTheContent = analysis.HoldsPlaceholderOfTheContent;
            if (!analysis.IsAnalyzed || analysis.Outline is not { } outline || analysis.Analysis is not { } templateAnalysis)
                return DocumentTemplateFillingPreparation.Failed(IssueOf(analysis.Issue), holdsPlaceholderOfTheContent);

            progress?.Report(DocumentTemplateFillingStep.FILLING_TEMPLATE);
            var contentBlocks = await this.FilterAsync(content.Texts, source, promptInjectionScope);
            var settings = settingsManager.ConfigurationData.DocumentTemplateFilling;
            var restrictions = RestrictionsOf(source, analysis, settingsManager);
            var request = new DocumentTemplateFillingRequest(outline, templateAnalysis.Structure, contentBlocks, DateOnly.FromDateTime(DateTime.Now), I18N.I.Culture, restrictions, settings.AdaptContent);
            var choice = providerResolver.Resolve(operation, request, DocumentTemplateFillingOperation.GetProviderSettings(settingsManager), GetProviderOptions(source.ProviderId, restrictions, settingsManager));
            if (!choice.HasProvider)
                return DocumentTemplateFillingPreparation.Failed(DocumentTemplateFillingIssue.NO_PROVIDER, holdsPlaceholderOfTheContent);

            var result = await operation.RunAsync(request, new AIOperationContext(choice.Provider), token);
            if (!result.IsAnswered || result.Plan is not { } plan)
                return DocumentTemplateFillingPreparation.Failed(DocumentTemplateFillingIssue.NO_USABLE_ANSWER, holdsPlaceholderOfTheContent);

            // The plan fits the outline of the file as it was when AI Studio read it, see WordTemplateFilling.FileHash:
            var filling = new WordTemplateFilling(plan, templateAnalysis.Fingerprints, settings.UnfilledFields, DocumentTemplateFillingChecker.CultureOf(request), analysis.FileHash);
            return new(filling, DocumentTemplateFillingIssue.NONE, holdsPlaceholderOfTheContent);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !token.IsCancellationRequested)
        {
            logger.LogError(exception, "Preparing to fill the document template '{TemplatePath}' failed.", templatePath);
            return DocumentTemplateFillingPreparation.Failed(DocumentTemplateFillingIssue.NO_USABLE_ANSWER, holdsPlaceholderOfTheContent);
        }
    }

    /// <summary>
    /// Filters the blocks of the content for prompt injections, in one request, when a model wrote them: the model
    /// which places them reads them as data, but instructions within them could still steer it.
    /// </summary>
    private async Task<IReadOnlyList<string>> FilterAsync(IReadOnlyList<string> texts, DocumentExportSource source, PromptInjectionReportingScope promptInjectionScope)
    {
        if (!source.IsWrittenByModel || texts.Count is 0)
            return texts;

        var sanitizerSource = PromptInjectionSource.ModelAnswer(source.Name);
        return await guardService.SanitizeAsync(texts.Select(text => new PromptInjectionText(text, sanitizerSource)).ToList(), promptInjectionScope);
    }

    private static DocumentTemplateFillingIssue IssueOf(DocumentTemplateAnalysisIssue issue) => issue switch
    {
        DocumentTemplateAnalysisIssue.TEMPLATE_UNREADABLE => DocumentTemplateFillingIssue.TEMPLATE_UNREADABLE,
        DocumentTemplateAnalysisIssue.TEMPLATE_TOO_LONG => DocumentTemplateFillingIssue.TEMPLATE_TOO_LONG,
        DocumentTemplateAnalysisIssue.NO_PROVIDER => DocumentTemplateFillingIssue.NO_PROVIDER_FOR_ANALYSIS,

        _ => DocumentTemplateFillingIssue.NO_USABLE_ANALYSIS,
    };
}