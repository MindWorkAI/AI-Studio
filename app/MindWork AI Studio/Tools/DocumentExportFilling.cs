using AIStudio.Settings;
using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.Security;

namespace AIStudio.Tools;

/// <summary>
/// What an export needs to fill a document template through the AI task: where its content comes from, and the
/// services which prepare the filling.
/// </summary>
/// <remarks>
/// The export runs apart from the component which started it, see DocumentExport, so it carries the services itself
/// instead of asking the component for them later.
/// </remarks>
/// <param name="Source">Where the content comes from.</param>
/// <param name="FillingService">Works out what goes where in the template.</param>
/// <param name="GuardService">Reports once per export what the prompt injection filter removed.</param>
public sealed record DocumentExportFilling(DocumentExportSource Source, DocumentTemplateFillingService FillingService, PromptInjectionGuardService GuardService)
{
    /// <summary>
    /// Returns what an export needs to fill a document template.
    /// </summary>
    /// <param name="source">Where the content comes from; null when that is unknown.</param>
    /// <param name="fillingService">Works out what goes where in the template.</param>
    /// <param name="guardService">Reports what the prompt injection filter removed.</param>
    /// <param name="settingsManager">The settings, which may switch the AI task off.</param>
    /// <returns>What the export needs; null when it writes the content in place of the sample text instead, because the
    /// settings switch the AI task off, or because nobody knows where the content comes from.</returns>
    public static DocumentExportFilling? Of(DocumentExportSource? source, DocumentTemplateFillingService fillingService, PromptInjectionGuardService guardService, SettingsManager settingsManager) =>
        source is not null && settingsManager.ConfigurationData.DocumentTemplateFilling.IsEnabled ? new(source, fillingService, guardService) : null;
}