using AIStudio.Settings;

namespace AIStudio.Tools;

/// <summary>
/// What an export needs to fill a document template through the AI task: where its content comes from, and where the
/// progress of the AI task shows.
/// </summary>
/// <param name="Source">Where the content comes from.</param>
/// <param name="DialogService">Shows the progress of the AI task, which the user may cancel.</param>
public sealed record DocumentExportFilling(DocumentExportSource Source, IDialogService DialogService)
{
    /// <summary>
    /// Returns what an export needs to fill a document template.
    /// </summary>
    /// <param name="source">Where the content comes from; null when that is unknown.</param>
    /// <param name="dialogService">Shows the progress of the AI task.</param>
    /// <param name="settingsManager">The settings, which may switch the AI task off.</param>
    /// <returns>What the export needs; null when it writes the content in place of the sample text instead, because the
    /// settings switch the AI task off, or because nobody knows where the content comes from.</returns>
    public static DocumentExportFilling? Of(DocumentExportSource? source, IDialogService dialogService, SettingsManager settingsManager) =>
        source is not null && settingsManager.ConfigurationData.DocumentTemplateFilling.IsEnabled ? new(source, dialogService) : null;
}