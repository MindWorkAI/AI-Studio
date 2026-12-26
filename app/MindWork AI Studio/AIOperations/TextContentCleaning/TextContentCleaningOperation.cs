using AIStudio.Provider;
using AIStudio.Settings;

namespace AIStudio.AIOperations.TextContentCleaning;

/// <summary>
/// Keeps the main content of a web page and removes the rest, such as navigation, advertisements, and cookie banners.
/// </summary>
public sealed class TextContentCleaningOperation(ILogger<TextContentCleaningOperation> logger, SettingsManager settingsManager) : AIOperationBase<TextContentCleaningRequest, TextContentCleaningResult>(logger, settingsManager)
{
    private const string JOB_DESCRIPTION =
        """
        You receive a Markdown document as input. Your goal is to identify the main content of the document
        and return it including Markdown formatting. Remove areas that do not belong to the main part of the
        document. For a blog article, return only the text of the article with its formatting. For a scientific
        paper, only the contents of the paper. Delete elements of navigation, advertisements, HTML artifacts,
        cookie banners, etc. If the content contains images, these images remain. The same applies to links.
        Ensure that links and images are present as valid Markdown:

        - Syntax of links: [link text](URL)
        - Syntax of images: ![alt text](URL)

        If you find relative links or images with relative paths, correct them to absolute paths. For this
        purpose, here is the source URL:
        """;

    /// <summary>
    /// Reads the provider settings of the operation.
    /// </summary>
    /// <param name="settingsManager">The settings to read.</param>
    /// <returns>The preferred provider and the minimum confidence, or none of them while the preselection is switched off.</returns>
    public static AIOperationProviderSettings GetProviderSettings(SettingsManager settingsManager)
    {
        var settings = settingsManager.ConfigurationData.TextContentCleaner;
        return settings.PreselectOptions
            ? new(settings.PreselectedProvider, settings.MinimumProviderConfidence)
            : AIOperationProviderSettings.NONE;
    }

    #region Overrides of AIOperationBase

    /// <inheritdoc />
    public override string Id => "Text Content Cleaning";

    /// <inheritdoc />
    public override Tools.Components Component => Tools.Components.AI_TASK_TEXT_CONTENT_CLEANER;

    /// <summary>
    /// A web page requires nothing of its own: the user chose to read it with the assistant.
    /// </summary>
    public override ConfidenceLevel GetRequiredConfidence(TextContentCleaningRequest request) => ConfidenceLevel.NONE;

    /// <summary>
    /// Asks the model for the main content of the page.
    /// </summary>
    /// <remarks>
    /// When the provider cuts the answer off, the page stays as it came: it holds everything, while nobody would notice
    /// what the cleaned one lacks.
    /// </remarks>
    public override async Task<TextContentCleaningResult> RunAsync(TextContentCleaningRequest request, AIOperationContext context, CancellationToken token = default)
    {
        var uncleaned = new TextContentCleaningResult(request.Markdown, false);
        if (string.IsNullOrWhiteSpace(request.Markdown) || string.IsNullOrWhiteSpace(request.SourceUrl))
            return uncleaned;

        var answer = await this.AskForAnswerAsync(request, context, $"{JOB_DESCRIPTION} `{request.SourceUrl}`.", request.Markdown, token);
        if (answer.EarlyEnd is not null)
            return uncleaned with { EarlyEnd = answer.EarlyEnd };

        return answer.IsEmpty ? uncleaned : new TextContentCleaningResult(answer.Text, true);
    }

    #endregion
}