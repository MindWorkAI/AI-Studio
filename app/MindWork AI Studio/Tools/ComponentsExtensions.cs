using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Imports;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tools;

public static class ComponentsExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ComponentsExtensions).Namespace, nameof(ComponentsExtensions));

    /// <param name="component">The component to look up.</param>
    extension(Components component)
    {
        /// <summary>
        /// Gets the preview feature a component belongs to. Components that are generally available
        /// return <see cref="PreviewFeatures.NONE"/>. This is the single place that maps a component to
        /// its preview feature, so visibility checks never need to special-case one assistant.
        /// </summary>
        /// <value>The required preview feature.</value>
        public PreviewFeatures RequiredPreviewFeature => component switch
        {
            Components.VISUAL_BRIEFING_ASSISTANT => PreviewFeatures.PRE_VISUAL_BRIEFING_ASSISTANT_2026,
            Components.BEYOND_FACTS_LAB_ASSISTANT => PreviewFeatures.PRE_BEYOND_FACTS_LAB_2026,
            Components.AGENT_MODE => PreviewFeatures.PRE_AGENT_MODE_2027,

            _ => PreviewFeatures.NONE,
        };

        /// <summary>
        /// Gets the category a built-in assistant belongs to, the same categories assistant plugins name.
        /// </summary>
        /// <remarks>
        /// This is the single place that maps a built-in assistant to its category. The assistants page
        /// shows the assistant in the section of this category, and whatever offers assistants elsewhere
        /// asks it, too. Components which are no assistant of their own, such as the chat or the AI operations,
        /// return PluginCategory.NONE.
        /// </remarks>
        /// <value>The category of the assistant.</value>
        public PluginCategory Category => component switch
        {
            Components.TEXT_SUMMARIZER_ASSISTANT => PluginCategory.COMMON,
            Components.TRANSLATION_ASSISTANT => PluginCategory.COMMON,
            Components.GRAMMAR_SPELLING_ASSISTANT => PluginCategory.COMMON,
            Components.REWRITE_ASSISTANT => PluginCategory.COMMON,
            Components.PROMPT_OPTIMIZER_ASSISTANT => PluginCategory.COMMON,
            Components.SYNONYMS_ASSISTANT => PluginCategory.COMMON,
            Components.MODEL_COMPARISON_ASSISTANT => PluginCategory.COMMON,
            Components.META_ASSISTANT => PluginCategory.COMMON,

            Components.EMAIL_ASSISTANT => PluginCategory.BUSINESS,
            Components.SWOT_ANALYSIS_ASSISTANT => PluginCategory.BUSINESS,
            Components.DOCUMENT_ANALYSIS_ASSISTANT => PluginCategory.BUSINESS,
            Components.BATCH_PROCESSING_ASSISTANT => PluginCategory.BUSINESS,
            Components.MY_TASKS_ASSISTANT => PluginCategory.BUSINESS,
            Components.AGENDA_ASSISTANT => PluginCategory.BUSINESS,
            Components.JOB_POSTING_ASSISTANT => PluginCategory.BUSINESS,
            Components.LEGAL_CHECK_ASSISTANT => PluginCategory.BUSINESS,
            Components.ICON_FINDER_ASSISTANT => PluginCategory.BUSINESS,
            Components.SLIDE_BUILDER_ASSISTANT => PluginCategory.BUSINESS,
            Components.VISUAL_BRIEFING_ASSISTANT => PluginCategory.BUSINESS,

            Components.BIAS_DAY_ASSISTANT => PluginCategory.EDUCATION,
            Components.BEYOND_FACTS_LAB_ASSISTANT => PluginCategory.EDUCATION,

            Components.CODING_ASSISTANT => PluginCategory.SOFTWARE_DEVELOPMENT,
            Components.ERI_ASSISTANT => PluginCategory.SOFTWARE_DEVELOPMENT,

            Components.I18N_ASSISTANT => PluginCategory.AI_STUDIO_DEVELOPMENT,
            Components.LOG_VIEWER_ASSISTANT => PluginCategory.AI_STUDIO_DEVELOPMENT,

            _ => PluginCategory.NONE,
        };

        /// <summary>
        /// Gets whether a component owns exactly one assistant session slot, so that a running session
        /// blocks starting another one and inactive sessions can be cleared as a group.
        /// </summary>
        /// <remarks>
        /// Components return <c>false</c> for three different reasons. The chat has no assistant sessions
        /// at all. Dynamic assistants key their sessions per plugin. The visual briefing assistant keys
        /// its sessions per briefing, the BeyondFacts Lab per step of a preparation, and the agent team
        /// keeps one session per task, so they own one slot per stored item rather than one per component.
        /// All must be excluded from the single-slot checks, which is why this is a capability and not a
        /// component comparison.
        /// </remarks>
        /// <value><c>true</c> when the component owns exactly one session slot.</value>
        public bool HasSingleSessionSlot => component switch
        {
            Components.CHAT or Components.DYNAMIC_ASSISTANT => false,
            Components.VISUAL_BRIEFING_ASSISTANT => false,
            Components.BEYOND_FACTS_LAB_ASSISTANT => false,
            Components.AGENT_MODE => false,

            _ => true,
        };

        /// <summary>
        /// Gets the kind of import owner a component creates for its attachments.
        /// </summary>
        /// <value>The import owner kind.</value>
        public ImportOwnerKind ImportOwnerKind => component switch
        {
            Components.VISUAL_BRIEFING_ASSISTANT => ImportOwnerKind.VISUAL_BRIEFING,

            _ => ImportOwnerKind.ASSISTANT,
        };

        public bool AllowSendTo => component switch
        {
            Components.NONE => false,
            Components.DYNAMIC_ASSISTANT => false,

            Components.ERI_ASSISTANT => false,
            Components.BIAS_DAY_ASSISTANT => false,
            Components.I18N_ASSISTANT => false,
            Components.DOCUMENT_ANALYSIS_ASSISTANT => false,
            Components.BATCH_PROCESSING_ASSISTANT => false,
            Components.MODEL_COMPARISON_ASSISTANT => false,
            Components.LOG_VIEWER_ASSISTANT => false,

            // The lab takes in nothing from other places, and its answers stay in its own steps:
            Components.BEYOND_FACTS_LAB_ASSISTANT => false,

            // The agent team takes in tasks, not the results of other places:
            Components.AGENT_MODE => false,

            Components.APP_SETTINGS => false,
            Components.WRITER => false,
        
            Components.AI_TASK_TEXT_CONTENT_CLEANER => false,
            Components.AI_TASK_DATA_SOURCE_SELECTION => false,
            Components.AI_TASK_RETRIEVAL_CONTEXT_VALIDATION => false,
            Components.AI_TASK_ASSISTANT_PLUGIN_AUDIT => false,
            Components.AI_TASK_CHAT_COMPRESSION => false,
            Components.AI_TASK_DOCUMENT_STRUCTURE_ANALYSIS => false,
            Components.AI_TASK_DOCUMENT_TEMPLATE_FILLING => false,
            Components.AI_TASK_IMAGE_DESCRIPTION => false,
            Components.AI_TASK_MAIL_TRUST => false,
            Components.META_ASSISTANT => false,
        
            _ => true,
        };

        public string Name => component switch
        {
            Components.GRAMMAR_SPELLING_ASSISTANT => TB("Grammar & Spelling Assistant"),
            Components.TEXT_SUMMARIZER_ASSISTANT => TB("Text Summarizer Assistant"),
            Components.SWOT_ANALYSIS_ASSISTANT => TB("SWOT Analysis Assistant"),
            Components.ICON_FINDER_ASSISTANT => TB("Icon Finder Assistant"),
            Components.TRANSLATION_ASSISTANT => TB("Translation Assistant"),
            Components.REWRITE_ASSISTANT => TB("Rewrite Assistant"),
            Components.PROMPT_OPTIMIZER_ASSISTANT => TB("Prompt Optimizer Assistant"),
            Components.AGENDA_ASSISTANT => TB("Agenda Assistant"),
            Components.CODING_ASSISTANT => TB("Coding Assistant"),
            Components.EMAIL_ASSISTANT => TB("E-Mail Assistant"),
            Components.LEGAL_CHECK_ASSISTANT => TB("Legal Check Assistant"),
            Components.SYNONYMS_ASSISTANT => TB("Synonym Assistant"),
            Components.MY_TASKS_ASSISTANT => TB("My Tasks Assistant"),
            Components.JOB_POSTING_ASSISTANT => TB("Job Posting Assistant"),
            Components.ERI_ASSISTANT => TB("ERI Server"),
            Components.I18N_ASSISTANT => TB("Localization Assistant"),
            Components.DOCUMENT_ANALYSIS_ASSISTANT => TB("Document Analysis Assistant"),
            Components.BATCH_PROCESSING_ASSISTANT => TB("Batch Processing Assistant"),
            Components.MODEL_COMPARISON_ASSISTANT => TB("Model Comparison Assistant"),
            Components.SLIDE_BUILDER_ASSISTANT => TB("Slide Assistant"),
            Components.VISUAL_BRIEFING_ASSISTANT => TB("Visual Briefing Assistant"),
            Components.META_ASSISTANT => TB("Assistant Builder"),
            Components.LOG_VIEWER_ASSISTANT => TB("Log Viewer Assistant"),
            Components.BEYOND_FACTS_LAB_ASSISTANT => TB("BeyondFacts Lab"),
            Components.AGENT_MODE => TB("Agent Team"),

            Components.CHAT => TB("New Chat"),
        
            _ => Enum.GetName(component)!,
        };

        public ComponentsData GetData() => component switch
        {
            Components.AGENDA_ASSISTANT => new(Event.SEND_TO_AGENDA_ASSISTANT, Routes.ASSISTANT_AGENDA),
            Components.CODING_ASSISTANT => new(Event.SEND_TO_CODING_ASSISTANT, Routes.ASSISTANT_CODING),
            Components.REWRITE_ASSISTANT => new(Event.SEND_TO_REWRITE_ASSISTANT, Routes.ASSISTANT_REWRITE),
            Components.PROMPT_OPTIMIZER_ASSISTANT => new(Event.SEND_TO_PROMPT_OPTIMIZER_ASSISTANT, Routes.ASSISTANT_PROMPT_OPTIMIZER),
            Components.EMAIL_ASSISTANT => new(Event.SEND_TO_EMAIL_ASSISTANT, Routes.ASSISTANT_EMAIL),
            Components.TRANSLATION_ASSISTANT => new(Event.SEND_TO_TRANSLATION_ASSISTANT, Routes.ASSISTANT_TRANSLATION),
            Components.ICON_FINDER_ASSISTANT => new(Event.SEND_TO_ICON_FINDER_ASSISTANT, Routes.ASSISTANT_ICON_FINDER),
            Components.GRAMMAR_SPELLING_ASSISTANT => new(Event.SEND_TO_GRAMMAR_SPELLING_ASSISTANT, Routes.ASSISTANT_GRAMMAR_SPELLING),
            Components.TEXT_SUMMARIZER_ASSISTANT => new(Event.SEND_TO_TEXT_SUMMARIZER_ASSISTANT, Routes.ASSISTANT_SUMMARIZER),
            Components.SWOT_ANALYSIS_ASSISTANT => new(Event.SEND_TO_SWOT_ANALYSIS_ASSISTANT, Routes.ASSISTANT_SWOT_ANALYSIS),
            Components.LEGAL_CHECK_ASSISTANT => new(Event.SEND_TO_LEGAL_CHECK_ASSISTANT, Routes.ASSISTANT_LEGAL_CHECK),
            Components.SYNONYMS_ASSISTANT => new(Event.SEND_TO_SYNONYMS_ASSISTANT, Routes.ASSISTANT_SYNONYMS),
            Components.MY_TASKS_ASSISTANT => new(Event.SEND_TO_MY_TASKS_ASSISTANT, Routes.ASSISTANT_MY_TASKS),
            Components.JOB_POSTING_ASSISTANT => new(Event.SEND_TO_JOB_POSTING_ASSISTANT, Routes.ASSISTANT_JOB_POSTING),
            Components.DOCUMENT_ANALYSIS_ASSISTANT => new(Event.SEND_TO_DOCUMENT_ANALYSIS_ASSISTANT, Routes.ASSISTANT_DOCUMENT_ANALYSIS),
            Components.SLIDE_BUILDER_ASSISTANT => new(Event.SEND_TO_SLIDE_BUILDER_ASSISTANT, Routes.ASSISTANT_SLIDE_BUILDER),
            Components.VISUAL_BRIEFING_ASSISTANT => new(Event.SEND_TO_VISUAL_BRIEFING_ASSISTANT, Routes.ASSISTANT_VISUAL_BRIEFING),
        
            Components.CHAT => new(Event.SEND_TO_CHAT, Routes.CHAT),
        
            _ => new(Event.NONE, Routes.ASSISTANTS),
        };

        public ConfidenceLevel MinimumConfidence(SettingsManager settingsManager) => component switch
        {
            Components.GRAMMAR_SPELLING_ASSISTANT => settingsManager.ConfigurationData.GrammarSpelling.PreselectOptions ? settingsManager.ConfigurationData.GrammarSpelling.MinimumProviderConfidence : default,
            Components.ICON_FINDER_ASSISTANT => settingsManager.ConfigurationData.IconFinder.PreselectOptions ? settingsManager.ConfigurationData.IconFinder.MinimumProviderConfidence : default,
            Components.REWRITE_ASSISTANT => settingsManager.ConfigurationData.RewriteImprove.PreselectOptions ? settingsManager.ConfigurationData.RewriteImprove.MinimumProviderConfidence : default,
            Components.PROMPT_OPTIMIZER_ASSISTANT => settingsManager.ConfigurationData.PromptOptimizer.PreselectOptions ? settingsManager.ConfigurationData.PromptOptimizer.MinimumProviderConfidence : default,
            Components.TRANSLATION_ASSISTANT => settingsManager.ConfigurationData.Translation.PreselectOptions ? settingsManager.ConfigurationData.Translation.MinimumProviderConfidence : default,
            Components.AGENDA_ASSISTANT => settingsManager.ConfigurationData.Agenda.PreselectOptions ? settingsManager.ConfigurationData.Agenda.MinimumProviderConfidence : default,
            Components.CODING_ASSISTANT => settingsManager.ConfigurationData.Coding.PreselectOptions ? settingsManager.ConfigurationData.Coding.MinimumProviderConfidence : default,
            Components.TEXT_SUMMARIZER_ASSISTANT => settingsManager.ConfigurationData.TextSummarizer.PreselectOptions ? settingsManager.ConfigurationData.TextSummarizer.MinimumProviderConfidence : default,
            Components.SWOT_ANALYSIS_ASSISTANT => settingsManager.ConfigurationData.SWOTAnalysis.PreselectOptions ? settingsManager.ConfigurationData.SWOTAnalysis.MinimumProviderConfidence : default,
            Components.EMAIL_ASSISTANT => settingsManager.ConfigurationData.EMail.PreselectOptions ? settingsManager.ConfigurationData.EMail.MinimumProviderConfidence : default,
            Components.LEGAL_CHECK_ASSISTANT => settingsManager.ConfigurationData.LegalCheck.PreselectOptions ? settingsManager.ConfigurationData.LegalCheck.MinimumProviderConfidence : default,
            Components.SYNONYMS_ASSISTANT => settingsManager.ConfigurationData.Synonyms.PreselectOptions ? settingsManager.ConfigurationData.Synonyms.MinimumProviderConfidence : default,
            Components.MY_TASKS_ASSISTANT => settingsManager.ConfigurationData.MyTasks.PreselectOptions ? settingsManager.ConfigurationData.MyTasks.MinimumProviderConfidence : default,
            Components.JOB_POSTING_ASSISTANT => settingsManager.ConfigurationData.JobPostings.PreselectOptions ? settingsManager.ConfigurationData.JobPostings.MinimumProviderConfidence : default,
            Components.BIAS_DAY_ASSISTANT => settingsManager.ConfigurationData.BiasOfTheDay.PreselectOptions ? settingsManager.ConfigurationData.BiasOfTheDay.MinimumProviderConfidence : default,
            Components.ERI_ASSISTANT => settingsManager.ConfigurationData.ERI.PreselectOptions ? settingsManager.ConfigurationData.ERI.MinimumProviderConfidence : default,
            Components.SLIDE_BUILDER_ASSISTANT => settingsManager.ConfigurationData.SlideBuilder.PreselectOptions ? settingsManager.ConfigurationData.SlideBuilder.MinimumProviderConfidence : default,
            Components.META_ASSISTANT => settingsManager.ConfigurationData.AssistantBuilder.PreselectOptions ? settingsManager.ConfigurationData.AssistantBuilder.MinimumProviderConfidence : default,
            Components.VISUAL_BRIEFING_ASSISTANT => settingsManager.ConfigurationData.VisualBriefing.MinimumProviderConfidence,

            // Unpublished research is the usual material of the lab, so its minimum never drops below the floor:
            Components.BEYOND_FACTS_LAB_ASSISTANT => settingsManager.ConfigurationData.BeyondFactsLab.MinimumProviderConfidence > DataBeyondFactsLab.MINIMUM_CONFIDENCE_FLOOR ? settingsManager.ConfigurationData.BeyondFactsLab.MinimumProviderConfidence : DataBeyondFactsLab.MINIMUM_CONFIDENCE_FLOOR,

            // The minimum confidence for the Document Analysis Assistant is set per policy.
            // We do this inside the Document Analysis Assistant component:
            Components.DOCUMENT_ANALYSIS_ASSISTANT => ConfidenceLevel.NONE,

            // A policy-specific minimum is merged with this component default inside
            // the Batch Processing Assistant; the stricter level wins.
            Components.BATCH_PROCESSING_ASSISTANT => settingsManager.ConfigurationData.BatchProcessing.PreselectOptions ? settingsManager.ConfigurationData.BatchProcessing.MinimumProviderConfidence : default,
            Components.MODEL_COMPARISON_ASSISTANT => settingsManager.ConfigurationData.ModelComparison.PreselectOptions ? settingsManager.ConfigurationData.ModelComparison.MinimumProviderConfidence : default,

            // For every provider which works for an agent team, whatever role it plays, see DataAgentMode:
            Components.AGENT_MODE => settingsManager.ConfigurationData.AgentMode.MinimumProviderConfidence,

            Components.AI_TASK_TEXT_CONTENT_CLEANER => settingsManager.ConfigurationData.TextContentCleaner.PreselectOptions ? settingsManager.ConfigurationData.TextContentCleaner.MinimumProviderConfidence : default,
            Components.AI_TASK_DATA_SOURCE_SELECTION => settingsManager.ConfigurationData.DataSourceSelection.PreselectOptions ? settingsManager.ConfigurationData.DataSourceSelection.MinimumProviderConfidence : default,
            Components.AI_TASK_RETRIEVAL_CONTEXT_VALIDATION => settingsManager.ConfigurationData.RetrievalContextValidation.PreselectOptions ? settingsManager.ConfigurationData.RetrievalContextValidation.MinimumProviderConfidence : default,
            Components.AI_TASK_ASSISTANT_PLUGIN_AUDIT => settingsManager.ConfigurationData.AssistantPluginAudit.MinimumProviderConfidence,

            // Without a switch for its preselection, and only for the provider picked for it, see DataChatCompression:
            Components.AI_TASK_CHAT_COMPRESSION => settingsManager.ConfigurationData.ChatCompression.MinimumProviderConfidence,

            // Without a switch for its preselection, and for every provider which analyzes, see DataDocumentStructureAnalysis:
            Components.AI_TASK_DOCUMENT_STRUCTURE_ANALYSIS => settingsManager.ConfigurationData.DocumentStructureAnalysis.MinimumProviderConfidence,

            // Without a switch for its preselection, and for every provider which fills, see DataDocumentTemplateFilling:
            Components.AI_TASK_DOCUMENT_TEMPLATE_FILLING => settingsManager.ConfigurationData.DocumentTemplateFilling.MinimumProviderConfidence,

            // Without a switch for its preselection, and for every provider which describes an image, see DataImageDescription:
            Components.AI_TASK_IMAGE_DESCRIPTION => settingsManager.ConfigurationData.ImageDescription.MinimumProviderConfidence,

            // Without a switch for its preselection, and for every provider which checks a mail, see DataMailTrust:
            Components.AI_TASK_MAIL_TRUST => settingsManager.ConfigurationData.MailTrust.MinimumProviderConfidence,

            _ => default,
        };

        public AIStudio.Settings.Provider PreselectedProvider(SettingsManager settingsManager) => component switch
        {
            Components.GRAMMAR_SPELLING_ASSISTANT => settingsManager.ConfigurationData.GrammarSpelling.PreselectOptions ? settingsManager.GetProviderById(settingsManager.ConfigurationData.GrammarSpelling.PreselectedProvider) : Settings.Provider.NONE,
            Components.ICON_FINDER_ASSISTANT => settingsManager.ConfigurationData.IconFinder.PreselectOptions ? settingsManager.GetProviderById(settingsManager.ConfigurationData.IconFinder.PreselectedProvider) : Settings.Provider.NONE,
            Components.REWRITE_ASSISTANT => settingsManager.ConfigurationData.RewriteImprove.PreselectOptions ? settingsManager.GetProviderById(settingsManager.ConfigurationData.RewriteImprove.PreselectedProvider) : Settings.Provider.NONE,
            Components.PROMPT_OPTIMIZER_ASSISTANT => settingsManager.ConfigurationData.PromptOptimizer.PreselectOptions ? settingsManager.GetProviderById(settingsManager.ConfigurationData.PromptOptimizer.PreselectedProvider) : Settings.Provider.NONE,
            Components.TRANSLATION_ASSISTANT => settingsManager.ConfigurationData.Translation.PreselectOptions ? settingsManager.GetProviderById(settingsManager.ConfigurationData.Translation.PreselectedProvider) : Settings.Provider.NONE,
            Components.AGENDA_ASSISTANT => settingsManager.ConfigurationData.Agenda.PreselectOptions ? settingsManager.GetProviderById(settingsManager.ConfigurationData.Agenda.PreselectedProvider) : Settings.Provider.NONE,
            Components.CODING_ASSISTANT => settingsManager.ConfigurationData.Coding.PreselectOptions ? settingsManager.GetProviderById(settingsManager.ConfigurationData.Coding.PreselectedProvider) : Settings.Provider.NONE,
            Components.TEXT_SUMMARIZER_ASSISTANT => settingsManager.ConfigurationData.TextSummarizer.PreselectOptions ? settingsManager.GetProviderById(settingsManager.ConfigurationData.TextSummarizer.PreselectedProvider) : Settings.Provider.NONE,
            Components.SWOT_ANALYSIS_ASSISTANT => settingsManager.ConfigurationData.SWOTAnalysis.PreselectOptions ? settingsManager.GetProviderById(settingsManager.ConfigurationData.SWOTAnalysis.PreselectedProvider) : Settings.Provider.NONE,
            Components.EMAIL_ASSISTANT => settingsManager.ConfigurationData.EMail.PreselectOptions ? settingsManager.GetProviderById(settingsManager.ConfigurationData.EMail.PreselectedProvider) : Settings.Provider.NONE,
            Components.LEGAL_CHECK_ASSISTANT => settingsManager.ConfigurationData.LegalCheck.PreselectOptions ? settingsManager.GetProviderById(settingsManager.ConfigurationData.LegalCheck.PreselectedProvider) : Settings.Provider.NONE,
            Components.SYNONYMS_ASSISTANT => settingsManager.ConfigurationData.Synonyms.PreselectOptions ? settingsManager.GetProviderById(settingsManager.ConfigurationData.Synonyms.PreselectedProvider) : Settings.Provider.NONE,
            Components.MY_TASKS_ASSISTANT => settingsManager.ConfigurationData.MyTasks.PreselectOptions ? settingsManager.GetProviderById(settingsManager.ConfigurationData.MyTasks.PreselectedProvider) : Settings.Provider.NONE,
            Components.JOB_POSTING_ASSISTANT => settingsManager.ConfigurationData.JobPostings.PreselectOptions ? settingsManager.GetProviderById(settingsManager.ConfigurationData.JobPostings.PreselectedProvider) : Settings.Provider.NONE,
            Components.BIAS_DAY_ASSISTANT => settingsManager.ConfigurationData.BiasOfTheDay.PreselectOptions ? settingsManager.GetProviderById(settingsManager.ConfigurationData.BiasOfTheDay.PreselectedProvider) : Settings.Provider.NONE,
            Components.ERI_ASSISTANT => settingsManager.ConfigurationData.ERI.PreselectOptions ? settingsManager.GetProviderById(settingsManager.ConfigurationData.ERI.PreselectedProvider) : Settings.Provider.NONE,
            Components.I18N_ASSISTANT => settingsManager.ConfigurationData.I18N.PreselectOptions ? settingsManager.GetProviderById(settingsManager.ConfigurationData.I18N.PreselectedProvider) : Settings.Provider.NONE,
            Components.SLIDE_BUILDER_ASSISTANT => settingsManager.ConfigurationData.SlideBuilder.PreselectOptions ? settingsManager.GetProviderById(settingsManager.ConfigurationData.SlideBuilder.PreselectedProvider) : Settings.Provider.NONE,
            Components.META_ASSISTANT => settingsManager.ConfigurationData.AssistantBuilder.PreselectOptions ? settingsManager.GetProviderById(settingsManager.ConfigurationData.AssistantBuilder.PreselectedProvider) : Settings.Provider.NONE,
            Components.VISUAL_BRIEFING_ASSISTANT => settingsManager.GetProviderById(settingsManager.ConfigurationData.VisualBriefing.PreselectedProvider),
            Components.BEYOND_FACTS_LAB_ASSISTANT => settingsManager.GetProviderById(settingsManager.ConfigurationData.BeyondFactsLab.PreselectedProvider),

            // The Document Analysis Assistant does not have a preselected provider at the component level.
            // The provider is selected per policy instead. We do this inside the Document Analysis Assistant component.
            Components.DOCUMENT_ANALYSIS_ASSISTANT => Settings.Provider.NONE,

            Components.BATCH_PROCESSING_ASSISTANT => settingsManager.ConfigurationData.BatchProcessing.PreselectOptions ? settingsManager.GetProviderById(settingsManager.ConfigurationData.BatchProcessing.PreselectedProvider) : Settings.Provider.NONE,

            // The first model of a new comparison. The assistant resolves its options itself, see ModelComparisonPreselection,
            // because the option may also preselect no model at all, which GetPreselectedProvider cannot express:
            Components.MODEL_COMPARISON_ASSISTANT => settingsManager.ConfigurationData.ModelComparison.PreselectOptions ? settingsManager.GetProviderById(settingsManager.ConfigurationData.ModelComparison.PreselectedProvider) : Settings.Provider.NONE,

            // Dynamic assistants have no dedicated settings yet, so they derive their defaults from the chat:
            Components.DYNAMIC_ASSISTANT or Components.CHAT => settingsManager.ConfigurationData.Chat.PreselectOptions ? settingsManager.GetProviderById(settingsManager.ConfigurationData.Chat.PreselectedProvider) : Settings.Provider.NONE,

            // The AI operations choose their provider through AIOperationProviderResolver, see AIOperations/AGENTS.md.
            _ => Settings.Provider.NONE,
        };

        public ProfilePreselection GetProfilePreselection(SettingsManager settingsManager)
        {
            var storedValue = component switch
            {
                Components.AGENDA_ASSISTANT => settingsManager.ConfigurationData.Agenda.PreselectOptions ? settingsManager.ConfigurationData.Agenda.PreselectedProfile : string.Empty,
                Components.CODING_ASSISTANT => settingsManager.ConfigurationData.Coding.PreselectOptions ? settingsManager.ConfigurationData.Coding.PreselectedProfile : string.Empty,
                Components.EMAIL_ASSISTANT => settingsManager.ConfigurationData.EMail.PreselectOptions ? settingsManager.ConfigurationData.EMail.PreselectedProfile : string.Empty,
                Components.LEGAL_CHECK_ASSISTANT => settingsManager.ConfigurationData.LegalCheck.PreselectOptions ? settingsManager.ConfigurationData.LegalCheck.PreselectedProfile : string.Empty,
                Components.MY_TASKS_ASSISTANT => settingsManager.ConfigurationData.MyTasks.PreselectOptions ? settingsManager.ConfigurationData.MyTasks.PreselectedProfile : string.Empty,
                Components.BIAS_DAY_ASSISTANT => settingsManager.ConfigurationData.BiasOfTheDay.PreselectOptions ? settingsManager.ConfigurationData.BiasOfTheDay.PreselectedProfile : string.Empty,
                Components.ERI_ASSISTANT => settingsManager.ConfigurationData.ERI.PreselectOptions ? settingsManager.ConfigurationData.ERI.PreselectedProfile : string.Empty,
                Components.SLIDE_BUILDER_ASSISTANT => settingsManager.ConfigurationData.SlideBuilder.PreselectOptions ? settingsManager.ConfigurationData.SlideBuilder.PreselectedProfile : string.Empty,
                Components.VISUAL_BRIEFING_ASSISTANT => settingsManager.ConfigurationData.VisualBriefing.PreselectedProfile,
                // Dynamic assistants have no dedicated settings yet, so they derive their defaults from the chat:
                Components.DYNAMIC_ASSISTANT or Components.CHAT => settingsManager.ConfigurationData.Chat.PreselectOptions ? settingsManager.ConfigurationData.Chat.PreselectedProfile : string.Empty,

                // The Document Analysis Assistant does not have a preselected profile at the component level.
                // The profile is selected per policy instead. We do this inside the Document Analysis Assistant component:
                Components.DOCUMENT_ANALYSIS_ASSISTANT => Profile.NO_PROFILE.Id,

                // The lab works with what the person enters in each preparation and never with a profile:
                Components.BEYOND_FACTS_LAB_ASSISTANT => Profile.NO_PROFILE.Id,

                _ => string.Empty,
            };

            return ProfilePreselection.FromStoredValue(storedValue);
        }

        public ChatTemplate PreselectedChatTemplate(SettingsManager settingsManager) => component switch
        {
            // Dynamic assistants have no dedicated settings yet, so they derive their defaults from the chat:
            Components.DYNAMIC_ASSISTANT or Components.CHAT => settingsManager.ConfigurationData.Chat.PreselectOptions ? settingsManager.GetChatTemplateById(settingsManager.ConfigurationData.Chat.PreselectedChatTemplate) : ChatTemplate.NO_CHAT_TEMPLATE,
        
            _ => ChatTemplate.NO_CHAT_TEMPLATE,
        };

        /// <summary>
        /// Gets where a component shows its tool selection, and which of the given settings hold it.
        /// </summary>
        /// <remarks>
        /// This is the single place that maps a component to its tool selection: whether the selection shows, which
        /// tools it preselects, and what the settings dialog of the component offers all follow it. A configuration
        /// plugin presets or locks ShowToolSelection and PreselectedToolIds like any other setting of the component.
        /// The document analysis has no tool selection on purpose: its policy names the tools, so the user has nothing
        /// to select.
        /// </remarks>
        /// <param name="data">The settings to take the tool selection from.</param>
        /// <returns>The tool selection of the component, or ToolSelectionSettings.NONE.</returns>
        public ToolSelectionSettings GetToolSelection(Data data) => component switch
        {
            Components.CHAT => ToolSelectionSettings.AlwaysVisible(data.Chat),
            Components.CODING_ASSISTANT => ToolSelectionSettings.AlwaysVisible(data.Coding),
            Components.SLIDE_BUILDER_ASSISTANT => ToolSelectionSettings.AlwaysVisible(data.SlideBuilder),

            Components.META_ASSISTANT => ToolSelectionSettings.Optional(data.AssistantBuilder),
            Components.AGENDA_ASSISTANT => ToolSelectionSettings.Optional(data.Agenda),
            Components.BIAS_DAY_ASSISTANT => ToolSelectionSettings.Optional(data.BiasOfTheDay),
            Components.EMAIL_ASSISTANT => ToolSelectionSettings.Optional(data.EMail),
            Components.GRAMMAR_SPELLING_ASSISTANT => ToolSelectionSettings.Optional(data.GrammarSpelling),
            Components.I18N_ASSISTANT => ToolSelectionSettings.Optional(data.I18N),
            Components.ICON_FINDER_ASSISTANT => ToolSelectionSettings.Optional(data.IconFinder),
            Components.JOB_POSTING_ASSISTANT => ToolSelectionSettings.Optional(data.JobPostings),
            Components.LEGAL_CHECK_ASSISTANT => ToolSelectionSettings.Optional(data.LegalCheck),
            Components.MY_TASKS_ASSISTANT => ToolSelectionSettings.Optional(data.MyTasks),
            Components.REWRITE_ASSISTANT => ToolSelectionSettings.Optional(data.RewriteImprove),
            Components.SWOT_ANALYSIS_ASSISTANT => ToolSelectionSettings.Optional(data.SWOTAnalysis),
            Components.SYNONYMS_ASSISTANT => ToolSelectionSettings.Optional(data.Synonyms),
            Components.TEXT_SUMMARIZER_ASSISTANT => ToolSelectionSettings.Optional(data.TextSummarizer),
            Components.TRANSLATION_ASSISTANT => ToolSelectionSettings.Optional(data.Translation),

            Components.BATCH_PROCESSING_ASSISTANT => ToolSelectionSettings.InOwnField(data.BatchProcessing),

            _ => ToolSelectionSettings.NONE,
        };
    }
}