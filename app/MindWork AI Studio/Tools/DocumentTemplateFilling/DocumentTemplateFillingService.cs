using AIStudio.AIOperations;
using AIStudio.Chat;
using AIStudio.Settings;

namespace AIStudio.Tools.DocumentTemplateFilling;

/// <summary>
/// Fills Word templates with the content of an export, through the AI task which decides what goes where.
/// </summary>
public sealed class DocumentTemplateFillingService
{
    /// <summary>
    /// The providers which may fill a template, besides the one of the AI task: the one which wrote the content to
    /// export, then the app-wide default.
    /// </summary>
    /// <remarks>
    /// The minimum confidence of the AI task applies to all of them, and every one has to be allowed to see the
    /// content, as far as its restrictions say, e.g., those of the chat which wrote it. So without a provider of
    /// its own, the task runs with the provider which already saw the content; the app-wide default steps in only
    /// when that one is gone or does not pass these checks.
    /// </remarks>
    /// <param name="authorProviderId">The ID of the provider which wrote the content to export; null or empty for none.</param>
    /// <param name="restrictions">What the content demands of every provider which sees it.</param>
    /// <param name="settingsManager">The settings.</param>
    /// <returns>The options.</returns>
    public static AIOperationProviderOptions GetProviderOptions(string? authorProviderId, ChatRestrictions restrictions, SettingsManager settingsManager) => new()
    {
        FallbackProviderIds = [authorProviderId, settingsManager.AppDefaultProviderId],
        OwnMinimumConfidenceAppliesToFallbacks = true,
        CheckProvider = provider => restrictions.IsLLMProviderAllowed(provider) ? AIOperationProviderIssue.NONE : AIOperationProviderIssue.NOT_ALLOWED_FOR_CONTENT,
    };
}