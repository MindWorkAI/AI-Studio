using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Security;
using AIStudio.Tools.Word;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Fills a document template which is not prepared for the content through the AI task which does so for an export.
/// </summary>
/// <remarks>
/// The model which calls the tool never sees such a template, whose texts AI Studio keeps from it. So the AI task reads
/// the template and decides what goes where, with the model chosen for it in the settings. That model reads the text of
/// the document, so it has to meet everything the chat demands, and the confirmation of the call names it.
/// </remarks>
/// <param name="fillingService">Works out what goes where.</param>
/// <param name="guardService">Reports what the prompt injection filter removed.</param>
/// <param name="settingsManager">The settings, which may switch the AI task off.</param>
internal sealed class DocumentTemplateAITask(DocumentTemplateFillingService fillingService, PromptInjectionGuardService guardService, SettingsManager settingsManager)
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(DocumentTemplateAITask).Namespace, nameof(DocumentTemplateAITask));

    private bool IsEnabled => settingsManager.ConfigurationData.DocumentTemplateFilling.IsEnabled;

    /// <summary>
    /// Says who gets to see the text of the document, or what happens to the text instead.
    /// </summary>
    /// <param name="chat">The chat of the call.</param>
    /// <param name="provider">The provider the call came from.</param>
    public IReadOnlyList<ToolCallSentence> Describe(ChatThread chat, IProvider provider)
    {
        if (!this.IsEnabled)
            return [new(TB("The text takes the place of the sample text of the template."))];

        var source = this.SourceOf(chat, provider);
        var filling = fillingService.PreviewProvider(source);
        if (!filling.HasProvider)
            return [new(TB("None of the configured AI models may see this text and fill the template, so the text takes the place of the sample text of the template."))];

        if (provider.HidesIdentity)
            return [new(TB("AI Studio sends the text to an AI model, which decides what goes where in the template."))];

        var sentences = new List<ToolCallSentence>
        {
            new(TB("AI Studio sends the text to the model '{0}' of the provider '{1}', which decides what goes where in the template."), [ToolCallValue.Of(filling.Provider.Model.ToString()), ToolCallValue.Of(filling.Provider.InstanceName)]),
        };

        // Another model may read the template, though never the text:
        var analysis = fillingService.PreviewAnalysisProvider(source);
        if (analysis.HasProvider && analysis.Provider.Id != filling.Provider.Id)
            sentences.Add(new(TB("Unless AI Studio knows the template already, the model '{0}' of the provider '{1}' reads the template before."), [ToolCallValue.Of(analysis.Provider.Model.ToString()), ToolCallValue.Of(analysis.Provider.InstanceName)]));

        return sentences;
    }

    /// <summary>
    /// Returns what works out what goes where in the template, see DocumentWriteTemplate.PrepareFillingAsync.
    /// </summary>
    /// <param name="templatePath">The file of the template.</param>
    /// <param name="content">The text of the document.</param>
    /// <param name="context">The call.</param>
    /// <returns>Works it out; null while the settings switch the AI task off, so that the text takes the place of the sample text.</returns>
    public Func<CancellationToken, Task<DocumentTemplateFillingPreparation>>? PreparationOf(string templatePath, WordContent content, ToolExecutionContext context)
    {
        if (!this.IsEnabled)
            return null;

        return async token =>
        {
            await using var reportingScope = guardService.BeginAction(within: context.PromptInjectionScope);
            return await fillingService.PrepareAsync(templatePath, content, this.SourceOf(context.ChatThread, context.Provider), reportingScope, new DocumentTemplateStepProgress(context.ReportProgress), token);
        };
    }

    /// <summary>
    /// The chat as it stands right now, with everything it demands because of what it read so far.
    /// </summary>
    private DocumentExportSource SourceOf(ChatThread chat, IProvider provider) => DocumentExportSource.Of(chat.Name, chat.CaptureRestrictions(), provider.ConfiguredProviderId, settingsManager.GetMinimumConfidenceLevel(chat.RuntimeComponent));
}