using AIStudio.Chat;
using AIStudio.Dialogs.Settings;
using AIStudio.Tools.AssistantLaunch;
using AIStudio.Tools.AssistantSessions;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Assistants.SWOTAnalysis;

public partial class AssistantSWOTAnalysis : AssistantBaseCore<SettingsDialogSWOTAnalysis>
{
    [Inject]
    private ModelImageService ModelImageService { get; init; } = null!;

    [Inject]
    private PromptInjectionGuardService PromptInjectionGuard { get; init; } = null!;

    protected override Tools.Components Component => Tools.Components.SWOT_ANALYSIS_ASSISTANT;

    protected override string Title => T("SWOT Analysis");

    protected override string Description => T("This assistant serves as a strategic planning tool that systematically captures strengths, weaknesses, opportunities, and threats. It can assist in positioning and strategy development for companies, organizations, or individuals. The AI analyzes the four categories at the same time, then reconciles them and writes an overall assessment with prioritized actions.");

    protected override string SystemPrompt =>
        SwotAnalysisModeration.BuildSystemPrompt(this.OutputLanguageInstruction);

    protected override bool AllowProfiles => false;

    protected override bool ShowResult => !this.IsProcessing && this.analysisResult is not null;

    protected override string SubmitText => T("Create SWOT analysis");

    protected override Func<Task> SubmitAction => this.AnalyzeText;

    protected override bool SubmitDisabled => this.isCleanerRunning;

    protected override string SendToChatVisibleUserPromptText => T("Create a SWOT analysis of my content");

    protected override void ResetForm()
    {
        this.analysisResult = null;
        this.categoryAnalysisProgress.Clear();
        this.isGatheringSharedResearch = false;
        this.isModeratingAnalysis = false;
        this.isRepairingModeration = false;
        this.sharedResearchContext = string.Empty;
        this.inputText = string.Empty;
        this.webContentURL = string.Empty;
        this.analysisGoal = string.Empty;
        this.contextMaterials.Clear();
        if (!this.MightPreselectValues())
        {
            this.showWebContentReader = false;
            this.useContentCleaner = false;
            this.selectedTargetLanguage = CommonLanguages.AS_IS;
            this.customTargetLanguage = string.Empty;
            this.importantAspects = string.Empty;
        }
    }

    protected override bool MightPreselectValues()
    {
        if (this.SettingsManager.ConfigurationData.SWOTAnalysis.PreselectOptions)
        {
            this.showWebContentReader = this.SettingsManager.ConfigurationData.SWOTAnalysis.PreselectWebContentReader;
            this.useContentCleaner = this.SettingsManager.ConfigurationData.SWOTAnalysis.PreselectContentCleaner;
            this.selectedTargetLanguage = this.SettingsManager.ConfigurationData.SWOTAnalysis.PreselectedTargetLanguage;
            this.customTargetLanguage = this.SettingsManager.ConfigurationData.SWOTAnalysis.PreselectedOtherLanguage;
            this.importantAspects = this.SettingsManager.ConfigurationData.SWOTAnalysis.PreselectedImportantAspects;
            return true;
        }

        return false;
    }

    private bool showWebContentReader;
    private bool useContentCleaner;
    private string webContentURL = string.Empty;
    private string inputText = string.Empty;
    private string analysisGoal = string.Empty;
    private string importantAspects = string.Empty;
    private HashSet<FileAttachment> contextMaterials = [];
    private bool isCleanerRunning;
    private CommonLanguages selectedTargetLanguage = CommonLanguages.AS_IS;
    private string customTargetLanguage = string.Empty;
    private SwotAnalysisResult? analysisResult;
    private Dictionary<SwotAnalysisCategory, SwotCategoryAnalysisProgress> categoryAnalysisProgress = [];
    private bool isGatheringSharedResearch;
    private bool isModeratingAnalysis;
    private bool isRepairingModeration;
    private string sharedResearchContext = string.Empty;

    /// <summary>
    /// The answer of the shared research, whose sources the result takes over; null without research.
    /// </summary>
    /// <remarks>
    /// Kept out of the session state, as is the id of its thread: only the instance which runs the
    /// analysis finishes it, also after the user left the assistant.
    /// </remarks>
    private ContentText? sharedResearchAnswer;
    private Guid sharedResearchChatId;

    /// <summary>
    /// The tool collections the user allowed for the current analysis, see ApproveToolsForPrivateRunAsync.
    /// </summary>
    private HashSet<string> approvedToolCollectionIds = [];

    private string OutputLanguageInstruction => this.selectedTargetLanguage.PromptGeneralPurpose(this.customTargetLanguage);
    private static readonly AssistantSessionStateKey<bool> SHOW_WEB_CONTENT_READER_STATE_KEY = new(nameof(showWebContentReader));
    private static readonly AssistantSessionStateKey<bool> USE_CONTENT_CLEANER_STATE_KEY = new(nameof(useContentCleaner));
    private static readonly AssistantSessionStateKey<string> WEB_CONTENT_URL_STATE_KEY = new(nameof(webContentURL));
    private static readonly AssistantSessionStateKey<string> INPUT_TEXT_STATE_KEY = new(nameof(inputText));
    private static readonly AssistantSessionStateKey<string> ANALYSIS_GOAL_STATE_KEY = new(nameof(analysisGoal));
    private static readonly AssistantSessionStateKey<string> IMPORTANT_ASPECTS_STATE_KEY = new(nameof(importantAspects));
    private static readonly AssistantSessionStateKey<HashSet<FileAttachment>> CONTEXT_MATERIALS_STATE_KEY = new(nameof(contextMaterials));
    private static readonly AssistantSessionStateKey<bool> IS_CLEANER_RUNNING_STATE_KEY = new(nameof(isCleanerRunning), isKeptOutOfDrafts: true);
    private static readonly AssistantSessionStateKey<CommonLanguages> SELECTED_TARGET_LANGUAGE_STATE_KEY = new(nameof(selectedTargetLanguage));
    private static readonly AssistantSessionStateKey<string> CUSTOM_TARGET_LANGUAGE_STATE_KEY = new(nameof(customTargetLanguage));
    private static readonly AssistantSessionStateKey<SwotAnalysisResult?> ANALYSIS_RESULT_STATE_KEY = new(nameof(analysisResult));
    private static readonly AssistantSessionStateKey<Dictionary<SwotAnalysisCategory, SwotCategoryAnalysisProgress>> CATEGORY_ANALYSIS_PROGRESS_STATE_KEY = new(nameof(categoryAnalysisProgress));
    private static readonly AssistantSessionStateKey<bool> IS_GATHERING_SHARED_RESEARCH_STATE_KEY = new(nameof(isGatheringSharedResearch), isKeptOutOfDrafts: true);
    private static readonly AssistantSessionStateKey<bool> IS_MODERATING_ANALYSIS_STATE_KEY = new(nameof(isModeratingAnalysis), isKeptOutOfDrafts: true);
    private static readonly AssistantSessionStateKey<bool> IS_REPAIRING_MODERATION_STATE_KEY = new(nameof(isRepairingModeration), isKeptOutOfDrafts: true);
    private static readonly AssistantSessionStateKey<string> SHARED_RESEARCH_CONTEXT_STATE_KEY = new(nameof(sharedResearchContext));

    /// <inheritdoc />
    protected override void CaptureCustomAssistantSessionState(AssistantSessionStateWriter state)
    {
        state.Set(SHOW_WEB_CONTENT_READER_STATE_KEY, this.showWebContentReader);
        state.Set(USE_CONTENT_CLEANER_STATE_KEY, this.useContentCleaner);
        state.Set(WEB_CONTENT_URL_STATE_KEY, this.webContentURL);
        state.Set(INPUT_TEXT_STATE_KEY, this.inputText);
        state.Set(ANALYSIS_GOAL_STATE_KEY, this.analysisGoal);
        state.Set(IMPORTANT_ASPECTS_STATE_KEY, this.importantAspects);
        state.SetHashSet(CONTEXT_MATERIALS_STATE_KEY, this.contextMaterials);
        state.Set(IS_CLEANER_RUNNING_STATE_KEY, this.isCleanerRunning);
        state.Set(SELECTED_TARGET_LANGUAGE_STATE_KEY, this.selectedTargetLanguage);
        state.Set(CUSTOM_TARGET_LANGUAGE_STATE_KEY, this.customTargetLanguage);
        state.Set(ANALYSIS_RESULT_STATE_KEY, this.analysisResult);
        state.SetDictionary(CATEGORY_ANALYSIS_PROGRESS_STATE_KEY, this.categoryAnalysisProgress);
        state.Set(IS_GATHERING_SHARED_RESEARCH_STATE_KEY, this.isGatheringSharedResearch);
        state.Set(IS_MODERATING_ANALYSIS_STATE_KEY, this.isModeratingAnalysis);
        state.Set(IS_REPAIRING_MODERATION_STATE_KEY, this.isRepairingModeration);
        state.Set(SHARED_RESEARCH_CONTEXT_STATE_KEY, this.sharedResearchContext);
    }

    /// <inheritdoc />
    protected override void RestoreCustomAssistantSessionState(AssistantSessionStateReader state)
    {
        state.Restore(SHOW_WEB_CONTENT_READER_STATE_KEY, value => this.showWebContentReader = value);
        state.Restore(USE_CONTENT_CLEANER_STATE_KEY, value => this.useContentCleaner = value);
        state.Restore(WEB_CONTENT_URL_STATE_KEY, value => this.webContentURL = value);
        state.Restore(INPUT_TEXT_STATE_KEY, value => this.inputText = value);
        state.Restore(ANALYSIS_GOAL_STATE_KEY, value => this.analysisGoal = value);
        state.Restore(IMPORTANT_ASPECTS_STATE_KEY, value => this.importantAspects = value);
        state.RestoreHashSet(CONTEXT_MATERIALS_STATE_KEY, this.contextMaterials);
        state.Restore(IS_CLEANER_RUNNING_STATE_KEY, value => this.isCleanerRunning = value);
        state.Restore(SELECTED_TARGET_LANGUAGE_STATE_KEY, value => this.selectedTargetLanguage = value);
        state.Restore(CUSTOM_TARGET_LANGUAGE_STATE_KEY, value => this.customTargetLanguage = value);
        state.Restore(ANALYSIS_RESULT_STATE_KEY, value => this.analysisResult = value);
        state.RestoreDictionary(CATEGORY_ANALYSIS_PROGRESS_STATE_KEY, this.categoryAnalysisProgress);
        state.Restore(IS_GATHERING_SHARED_RESEARCH_STATE_KEY, value => this.isGatheringSharedResearch = value);
        state.Restore(IS_MODERATING_ANALYSIS_STATE_KEY, value => this.isModeratingAnalysis = value);
        state.Restore(IS_REPAIRING_MODERATION_STATE_KEY, value => this.isRepairingModeration = value);
        state.Restore(SHARED_RESEARCH_CONTEXT_STATE_KEY, value => this.sharedResearchContext = value);
    }

    #region Overrides of AssistantBase

    protected override void ApplyTextLaunchPayload(TextLaunchPayload payload) => this.inputText = payload.Text;

    #endregion

    private string? ValidatingText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return TA("Please provide source material for the SWOT analysis. You can enter text, load a document, or import content from a website.");

        return null;
    }

    private string? ValidatingAnalysisGoal(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return TA("Please describe the goal the SWOT analysis should support.");

        return null;
    }

    private string? ValidateCustomLanguage(string language)
    {
        if (this.selectedTargetLanguage == CommonLanguages.OTHER && string.IsNullOrWhiteSpace(language))
            return TA("Please provide a custom language.");

        return null;
    }
}