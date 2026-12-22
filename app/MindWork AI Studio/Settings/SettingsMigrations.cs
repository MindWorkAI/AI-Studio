using System.Text.Json;

using AIStudio.Settings.DataModel;
using AIStudio.Settings.DataModel.PreviousModels;

using Host = AIStudio.Provider.SelfHosted.Host;

namespace AIStudio.Settings;

public static class SettingsMigrations
{
    public static Data Migrate(ILogger<SettingsManager> logger, Version previousVersion, string configData, JsonSerializerOptions jsonOptions)
    {
        switch (previousVersion)
        {
            case Version.V1:
                var configV1 = JsonSerializer.Deserialize<DataV1V3>(configData, jsonOptions);
                if (configV1 is null)
                {
                    logger.LogError("Failed to parse the v1 configuration. Using default values.");
                    return new();
                }

                configV1 = MigrateV1ToV2(logger, configV1);
                configV1 = MigrateV2ToV3(logger, configV1);
                var configV14 = MigrateV3ToV4(logger, configV1);
                var configV15 = MigrateV4ToV5(logger, configV14);
                var configV16 = MigrateV5ToV6(logger, configV15);
                var configV17 = MigrateV6ToV7(logger, configV16);
                return MigrateV7ToV8(logger, configV17);

            case Version.V2:
                var configV2 = JsonSerializer.Deserialize<DataV1V3>(configData, jsonOptions);
                if (configV2 is null)
                {
                    logger.LogError("Failed to parse the v2 configuration. Using default values.");
                    return new();
                }

                configV2 = MigrateV2ToV3(logger, configV2);
                var configV24 = MigrateV3ToV4(logger, configV2);
                var configV25 = MigrateV4ToV5(logger, configV24);
                var configV26 = MigrateV5ToV6(logger, configV25);
                var configV27 = MigrateV6ToV7(logger, configV26);
                return MigrateV7ToV8(logger, configV27);

            case Version.V3:
                var configV3 = JsonSerializer.Deserialize<DataV1V3>(configData, jsonOptions);
                if (configV3 is null)
                {
                    logger.LogError("Failed to parse the v3 configuration. Using default values.");
                    return new();
                }

                var configV34 = MigrateV3ToV4(logger, configV3);
                var configV35 = MigrateV4ToV5(logger, configV34);
                var configV36 = MigrateV5ToV6(logger, configV35);
                var configV37 = MigrateV6ToV7(logger, configV36);
                return MigrateV7ToV8(logger, configV37);

            case Version.V4:
                var configV4 = JsonSerializer.Deserialize<DataV4>(configData, jsonOptions);
                if (configV4 is null)
                {
                    logger.LogError("Failed to parse the v4 configuration. Using default values.");
                    return new();
                }

                var configV45 = MigrateV4ToV5(logger, configV4);
                var configV46 = MigrateV5ToV6(logger, configV45);
                var configV47 = MigrateV6ToV7(logger, configV46);
                return MigrateV7ToV8(logger, configV47);

            case Version.V5:
                var configV5 = JsonSerializer.Deserialize<DataV5>(configData, jsonOptions);
                if (configV5 is null)
                {
                    logger.LogError("Failed to parse the v5 configuration. Using default values.");
                    return new();
                }

                var configV56 = MigrateV5ToV6(logger, configV5);
                var configV57 = MigrateV6ToV7(logger, configV56);
                return MigrateV7ToV8(logger, configV57);

            case Version.V6:
                var configV6 = JsonSerializer.Deserialize<DataV6>(configData, jsonOptions);
                if (configV6 is null)
                {
                    logger.LogError("Failed to parse the v6 configuration. Using default values.");
                    return new();
                }

                var configV67 = MigrateV6ToV7(logger, configV6);
                return MigrateV7ToV8(logger, configV67);

            case Version.V7:
                var configV7 = JsonSerializer.Deserialize<DataV7>(configData, jsonOptions);
                if (configV7 is null)
                {
                    logger.LogError("Failed to parse the v7 configuration. Using default values.");
                    return new();
                }

                return MigrateV7ToV8(logger, configV7);

            default:
                logger.LogInformation("No configuration migration is needed.");
                var configV8 = JsonSerializer.Deserialize<Data>(configData, jsonOptions);
                if (configV8 is null)
                {
                    logger.LogError("Failed to parse the v8 configuration. Using default values.");
                    return new();
                }

                return configV8;
        }
    }

    private static DataV1V3 MigrateV1ToV2(ILogger<SettingsManager> logger, DataV1V3 previousData)
    {
        //
        // Summary:
        // In v1 we had no self-hosted providers. Thus, we had no hostnames.
        //

        logger.LogInformation("Migrating from v1 to v2...");
        return new()
        {
            Version = Version.V2,

            Providers = previousData.Providers.Select(provider => provider with { IsSelfHosted = false, Hostname = string.Empty }).ToList(),

            EnableSpellchecking = previousData.EnableSpellchecking,
            IsSavingEnergy = previousData.IsSavingEnergy,
            NextProviderNum = previousData.NextProviderNum,
            ShortcutSendBehavior = previousData.ShortcutSendBehavior,
            UpdateInterval = previousData.UpdateInterval,
        };
    }

    private static DataV1V3 MigrateV2ToV3(ILogger<SettingsManager> logger, DataV1V3 previousData)
    {
        //
        // Summary:
        // In v2, self-hosted providers had no host (LM Studio, llama.cpp, ollama, etc.)
        //

        logger.LogInformation("Migrating from v2 to v3...");
        return new()
        {
            Version = Version.V3,
            Providers = previousData.Providers.Select(provider =>
            {
                if(provider.IsSelfHosted)
                    return provider with { Host = Host.LM_STUDIO };

                return provider with { Host = Host.NONE };
            }).ToList(),

            EnableSpellchecking = previousData.EnableSpellchecking,
            IsSavingEnergy = previousData.IsSavingEnergy,
            NextProviderNum = previousData.NextProviderNum,
            ShortcutSendBehavior = previousData.ShortcutSendBehavior,
            UpdateInterval = previousData.UpdateInterval,
            WorkspaceStorageBehavior = previousData.WorkspaceStorageBehavior,
            WorkspaceStorageTemporaryMaintenancePolicy = previousData.WorkspaceStorageTemporaryMaintenancePolicy,
        };
    }

    private static DataV4 MigrateV3ToV4(ILogger<SettingsManager> logger, DataV1V3 previousConfig)
    {
        //
        // Summary:
        // We grouped the settings into different categories.
        //

        logger.LogInformation("Migrating from v3 to v4...");
        return new()
        {
            Version = Version.V4,
            Providers = previousConfig.Providers,
            NextProviderNum = previousConfig.NextProviderNum,

            App = new(x => x.App)
            {
                EnableSpellchecking = previousConfig.EnableSpellchecking,
                IsSavingEnergy = previousConfig.IsSavingEnergy,
                UpdateInterval = previousConfig.UpdateInterval,
                NavigationBehavior = previousConfig.NavigationBehavior,
            },

            Chat = new()
            {
                ShortcutSendBehavior = previousConfig.ShortcutSendBehavior,
                PreselectOptions = previousConfig.PreselectChatOptions,
                PreselectedProvider = previousConfig.PreselectedChatProvider,
            },

            Workspace = new()
            {
                StorageBehavior = previousConfig.WorkspaceStorageBehavior,
                StorageTemporaryMaintenancePolicy = previousConfig.WorkspaceStorageTemporaryMaintenancePolicy,
            },

            IconFinder = new()
            {
                PreselectOptions = previousConfig.PreselectIconOptions,
                PreselectedProvider = previousConfig.PreselectedIconProvider,
                PreselectedSource = previousConfig.PreselectedIconSource,
            },

            Translation = new()
            {
                PreselectLiveTranslation = previousConfig.PreselectLiveTranslation,
                DebounceIntervalMilliseconds = previousConfig.LiveTranslationDebounceIntervalMilliseconds,
                PreselectOptions = previousConfig.PreselectTranslationOptions,
                PreselectedProvider = previousConfig.PreselectedTranslationProvider,
                PreselectedTargetLanguage = previousConfig.PreselectedTranslationTargetLanguage,
                PreselectOtherLanguage = previousConfig.PreselectTranslationOtherLanguage,
                HideWebContentReader = previousConfig.HideWebContentReaderForTranslation,
                PreselectContentCleanerAgent = previousConfig.PreselectContentCleanerAgentForTranslation,
                PreselectWebContentReader = previousConfig.PreselectWebContentReaderForTranslation,
            },

            Coding = new()
            {
                PreselectOptions = previousConfig.PreselectCodingOptions,
                PreselectedProvider = previousConfig.PreselectedCodingProvider,
                PreselectedProgrammingLanguage = previousConfig.PreselectedCodingLanguage,
                PreselectedOtherProgrammingLanguage = previousConfig.PreselectedCodingOtherLanguage,
                PreselectCompilerMessages = previousConfig.PreselectCodingCompilerMessages,
            },

            TextSummarizer = new()
            {
                PreselectOptions = previousConfig.PreselectTextSummarizerOptions,
                PreselectedComplexity = previousConfig.PreselectedTextSummarizerComplexity,
                PreselectedProvider = previousConfig.PreselectedTextSummarizerProvider,
                PreselectedTargetLanguage = previousConfig.PreselectedTextSummarizerTargetLanguage,
                PreselectedOtherLanguage = previousConfig.PreselectedTextSummarizerOtherLanguage,
                PreselectedExpertInField = previousConfig.PreselectedTextSummarizerExpertInField,
                HideWebContentReader = previousConfig.HideWebContentReaderForTextSummarizer,
                PreselectContentCleanerAgent = previousConfig.PreselectContentCleanerAgentForTextSummarizer,
                PreselectWebContentReader = previousConfig.PreselectWebContentReaderForTextSummarizer,
            },

            TextContentCleaner = new()
            {
                PreselectAgentOptions = previousConfig.PreselectAgentTextContentCleanerOptions,
                PreselectedAgentProvider = previousConfig.PreselectedAgentTextContentCleanerProvider,
            },
        };
    }

    private static DataV5 MigrateV4ToV5(ILogger<SettingsManager> logger, DataV4 previousConfig)
    {
        //
        // Summary:
        // We renamed the LLM provider enum.
        //

        logger.LogInformation("Migrating from v4 to v5...");
        return new()
        {
            Version = Version.V5,
            Providers = previousConfig.Providers.MigrateFromV4ToV5(),
            LLMProviders = previousConfig.LLMProviders,
            Profiles = previousConfig.Profiles,
            NextProviderNum = previousConfig.NextProviderNum,
            NextProfileNum = previousConfig.NextProfileNum,
            App = previousConfig.App,
            Chat = previousConfig.Chat,
            Workspace = previousConfig.Workspace,
            IconFinder = previousConfig.IconFinder,
            Translation = previousConfig.Translation,
            Coding = previousConfig.Coding,
            TextSummarizer = previousConfig.TextSummarizer,
            TextContentCleaner = previousConfig.TextContentCleaner,
            Agenda = previousConfig.Agenda,
            GrammarSpelling = previousConfig.GrammarSpelling,
            RewriteImprove = previousConfig.RewriteImprove,
            EMail = previousConfig.EMail,
            LegalCheck = previousConfig.LegalCheck,
            Synonyms = previousConfig.Synonyms,
            MyTasks = previousConfig.MyTasks,
        };
    }

    private static DataV6 MigrateV5ToV6(ILogger<SettingsManager> logger, DataV5 previousConfig)
    {
        //
        // Summary:
        // We moved confidence settings out of LLM provider settings.
        //

        logger.LogInformation("Migrating from v5 to v6...");
        return new()
        {
            Version = Version.V6,
            Providers = previousConfig.Providers,
            Confidence = new()
            {
                EnforceGlobalMinimumConfidence = previousConfig.LLMProviders.EnforceGlobalMinimumConfidence,
                GlobalMinimumConfidence = previousConfig.LLMProviders.GlobalMinimumConfidence,
                ShowProviderConfidence = previousConfig.LLMProviders.ShowProviderConfidence,
                ConfidenceScheme = previousConfig.LLMProviders.ConfidenceScheme,
                CustomConfidenceScheme = previousConfig.LLMProviders.CustomConfidenceScheme,
            },
            EmbeddingProviders = previousConfig.EmbeddingProviders,
            TranscriptionProviders = previousConfig.TranscriptionProviders,
            DataSources = previousConfig.DataSources,
            Profiles = previousConfig.Profiles,
            ChatTemplates = previousConfig.ChatTemplates,
            EnabledPlugins = previousConfig.EnabledPlugins,
            ManagedEditableDefaults = previousConfig.ManagedEditableDefaults,
            AssistantPluginAudits = previousConfig.AssistantPluginAudits,
            NextProviderNum = previousConfig.NextProviderNum,
            NextEmbeddingNum = previousConfig.NextEmbeddingNum,
            NextTranscriptionNum = previousConfig.NextTranscriptionNum,
            NextDataSourceNum = previousConfig.NextDataSourceNum,
            NextProfileNum = previousConfig.NextProfileNum,
            NextChatTemplateNum = previousConfig.NextChatTemplateNum,
            NextDocumentAnalysisPolicyNum = previousConfig.NextDocumentAnalysisPolicyNum,
            App = previousConfig.App,
            Chat = previousConfig.Chat,
            Workspace = previousConfig.Workspace,
            IconFinder = previousConfig.IconFinder,
            Translation = previousConfig.Translation,
            Coding = previousConfig.Coding,
            ERI = previousConfig.ERI,
            DocumentAnalysis = previousConfig.DocumentAnalysis,
            MandatoryInformation = previousConfig.MandatoryInformation,
            TextSummarizer = previousConfig.TextSummarizer,
            TextContentCleaner = previousConfig.TextContentCleaner,
            AgentDataSourceSelection = previousConfig.AgentDataSourceSelection,
            AgentRetrievalContextValidation = previousConfig.AgentRetrievalContextValidation,
            AssistantPluginAudit = previousConfig.AssistantPluginAudit,
            Agenda = previousConfig.Agenda,
            GrammarSpelling = previousConfig.GrammarSpelling,
            RewriteImprove = previousConfig.RewriteImprove,
            PromptOptimizer = previousConfig.PromptOptimizer,
            EMail = previousConfig.EMail,
            SlideBuilder = previousConfig.SlideBuilder,
            LegalCheck = previousConfig.LegalCheck,
            Synonyms = previousConfig.Synonyms,
            MyTasks = previousConfig.MyTasks,
            JobPostings = previousConfig.JobPostings,
            BiasOfTheDay = previousConfig.BiasOfTheDay,
            I18N = previousConfig.I18N,
        };
    }

    /// <summary>
    /// The names of the managed settings which changed with version V7, by their former names.
    /// </summary>
    /// <remarks>
    /// The keys of ManagedLockedConfigurations, ManagedEditableDefaults, and ManagedUserValueSnapshots
    /// name a setting by its class and its property, so the former names of the AI tasks live on there.
    /// </remarks>
    internal static readonly IReadOnlyDictionary<string, string> MANAGED_SETTING_NAMES_V6_TO_V7 = new Dictionary<string, string>
    {
        ["DataTextContentCleaner.PreselectAgentOptions"] = "DataTextContentCleaner.PreselectOptions",
        ["DataTextContentCleaner.PreselectedAgentProvider"] = "DataTextContentCleaner.PreselectedProvider",
        ["DataAgentDataSourceSelection.PreselectAgentOptions"] = "DataDataSourceSelection.PreselectOptions",
        ["DataAgentDataSourceSelection.PreselectedAgentProvider"] = "DataDataSourceSelection.PreselectedProvider",
        ["DataAgentDataSourceSelection.MinimumProviderConfidence"] = "DataDataSourceSelection.MinimumProviderConfidence",
        ["DataAgentRetrievalContextValidation.EnableRetrievalContextValidation"] = "DataRetrievalContextValidation.EnableRetrievalContextValidation",
        ["DataAgentRetrievalContextValidation.PreselectAgentOptions"] = "DataRetrievalContextValidation.PreselectOptions",
        ["DataAgentRetrievalContextValidation.PreselectedAgentProvider"] = "DataRetrievalContextValidation.PreselectedProvider",
        ["DataAgentRetrievalContextValidation.MinimumProviderConfidence"] = "DataRetrievalContextValidation.MinimumProviderConfidence",
        ["DataAgentRetrievalContextValidation.NumParallelValidations"] = "DataRetrievalContextValidation.NumParallelValidations",
        ["DataAssistantPluginAudit.PreselectedAgentProvider"] = "DataAssistantPluginAudit.PreselectedProvider",
    };

    private static DataV7 MigrateV6ToV7(ILogger<SettingsManager> logger, DataV6 previousConfig)
    {
        //
        // Summary:
        // The background agents became AI tasks, so their settings no longer speak of agents: the data
        // source selection and the retrieval context validation got new classes, and every AI task
        // calls its options and its provider like the assistants do. The managed settings follow.
        // The Slide Assistant chooses its template among the document templates, by their IDs, instead
        // of by the path of a file.
        //

        logger.LogInformation("Migrating from v6 to v7...");
        var managedEditableDefaults = RenameManagedSettingsV6ToV7(previousConfig.ManagedEditableDefaults);
        var managedLockedConfigurations = RenameManagedSettingsV6ToV7(previousConfig.ManagedLockedConfigurations);
        var managedUserValueSnapshots = RenameManagedSettingsV6ToV7(previousConfig.ManagedUserValueSnapshots);
        // Version V6 knew no document templates, so the templates of the Slide Assistant are the first ones:
        List<DocumentTemplate> documentTemplates = [];
        uint nextDocumentTemplateNum = 1;
        var slideTemplate = MigrateSlideTemplateV6ToV7(previousConfig.SlideBuilder.TemplatePath, documentTemplates, ref nextDocumentTemplateNum, managedLockedConfigurations, managedEditableDefaults, managedUserValueSnapshots);

        return new()
        {
            Version = Version.V7,
            Providers = previousConfig.Providers,
            Confidence = previousConfig.Confidence,
            DataSourceSecurity = previousConfig.DataSourceSecurity,
            EmbeddingProviders = previousConfig.EmbeddingProviders,
            TranscriptionProviders = previousConfig.TranscriptionProviders,
            DataSources = previousConfig.DataSources,
            Mailboxes = previousConfig.Mailboxes,
            MailboxSettings = previousConfig.MailboxSettings,
            Profiles = previousConfig.Profiles,
            ChatTemplates = previousConfig.ChatTemplates,
            DocumentTemplates = documentTemplates,
            EnabledPlugins = previousConfig.EnabledPlugins,
            ManagedEditableDefaults = managedEditableDefaults,
            ManagedLockedConfigurations = managedLockedConfigurations,
            ManagedUserValueSnapshots = managedUserValueSnapshots,
            AssistantPluginAudits = previousConfig.AssistantPluginAudits,
            AppliedEnterpriseAssistantActivations = previousConfig.AppliedEnterpriseAssistantActivations,
            StoredDataPathsAreRelative = previousConfig.StoredDataPathsAreRelative,
            NextProviderNum = previousConfig.NextProviderNum,
            NextEmbeddingNum = previousConfig.NextEmbeddingNum,
            NextTranscriptionNum = previousConfig.NextTranscriptionNum,
            NextDataSourceNum = previousConfig.NextDataSourceNum,
            NextProfileNum = previousConfig.NextProfileNum,
            NextChatTemplateNum = previousConfig.NextChatTemplateNum,
            NextDocumentTemplateNum = nextDocumentTemplateNum,
            NextDocumentAnalysisPolicyNum = previousConfig.NextDocumentAnalysisPolicyNum,
            App = previousConfig.App,
            Chat = previousConfig.Chat,
            AssistantsPage = previousConfig.AssistantsPage,
            Workspace = previousConfig.Workspace,
            IconFinder = previousConfig.IconFinder,
            Translation = new()
            {
                DebounceIntervalMilliseconds = previousConfig.Translation.DebounceIntervalMilliseconds,
                PreselectOptions = previousConfig.Translation.PreselectOptions,
                PreselectLiveTranslation = previousConfig.Translation.PreselectLiveTranslation,
                HideWebContentReader = previousConfig.Translation.HideWebContentReader,
                PreselectWebContentReader = previousConfig.Translation.PreselectWebContentReader,
                PreselectContentCleaner = previousConfig.Translation.PreselectContentCleanerAgent,
                PreselectedTargetLanguage = previousConfig.Translation.PreselectedTargetLanguage,
                PreselectOtherLanguage = previousConfig.Translation.PreselectOtherLanguage,
                MinimumProviderConfidence = previousConfig.Translation.MinimumProviderConfidence,
                PreselectedProvider = previousConfig.Translation.PreselectedProvider,
            },
            Coding = previousConfig.Coding,
            ERI = previousConfig.ERI,
            DocumentAnalysis = previousConfig.DocumentAnalysis,
            BatchProcessing = previousConfig.BatchProcessing,
            MandatoryInformation = previousConfig.MandatoryInformation,
            TextSummarizer = new()
            {
                PreselectOptions = previousConfig.TextSummarizer.PreselectOptions,
                HideWebContentReader = previousConfig.TextSummarizer.HideWebContentReader,
                PreselectWebContentReader = previousConfig.TextSummarizer.PreselectWebContentReader,
                PreselectContentCleaner = previousConfig.TextSummarizer.PreselectContentCleanerAgent,
                PreselectedTargetLanguage = previousConfig.TextSummarizer.PreselectedTargetLanguage,
                PreselectedOtherLanguage = previousConfig.TextSummarizer.PreselectedOtherLanguage,
                PreselectedComplexity = previousConfig.TextSummarizer.PreselectedComplexity,
                PreselectedExpertInField = previousConfig.TextSummarizer.PreselectedExpertInField,
                PreselectedImportantAspects = previousConfig.TextSummarizer.PreselectedImportantAspects,
                MinimumProviderConfidence = previousConfig.TextSummarizer.MinimumProviderConfidence,
                PreselectedProvider = previousConfig.TextSummarizer.PreselectedProvider,
            },
            SWOTAnalysis = new()
            {
                PreselectOptions = previousConfig.SWOTAnalysis.PreselectOptions,
                HideWebContentReader = previousConfig.SWOTAnalysis.HideWebContentReader,
                PreselectWebContentReader = previousConfig.SWOTAnalysis.PreselectWebContentReader,
                PreselectContentCleaner = previousConfig.SWOTAnalysis.PreselectContentCleanerAgent,
                PreselectedTargetLanguage = previousConfig.SWOTAnalysis.PreselectedTargetLanguage,
                PreselectedOtherLanguage = previousConfig.SWOTAnalysis.PreselectedOtherLanguage,
                PreselectedImportantAspects = previousConfig.SWOTAnalysis.PreselectedImportantAspects,
                MinimumProviderConfidence = previousConfig.SWOTAnalysis.MinimumProviderConfidence,
                PreselectedProvider = previousConfig.SWOTAnalysis.PreselectedProvider,
            },
            TextContentCleaner = new(x => x.TextContentCleaner)
            {
                PreselectOptions = previousConfig.TextContentCleaner.PreselectAgentOptions,
                PreselectedProvider = previousConfig.TextContentCleaner.PreselectedAgentProvider,
                MinimumProviderConfidence = previousConfig.TextContentCleaner.MinimumProviderConfidence,
            },
            DataSourceSelection = new(x => x.DataSourceSelection)
            {
                PreselectOptions = previousConfig.AgentDataSourceSelection.PreselectAgentOptions,
                PreselectedProvider = previousConfig.AgentDataSourceSelection.PreselectedAgentProvider,
                MinimumProviderConfidence = previousConfig.AgentDataSourceSelection.MinimumProviderConfidence,
            },
            RetrievalContextValidation = new(x => x.RetrievalContextValidation)
            {
                EnableRetrievalContextValidation = previousConfig.AgentRetrievalContextValidation.EnableRetrievalContextValidation,
                PreselectOptions = previousConfig.AgentRetrievalContextValidation.PreselectAgentOptions,
                PreselectedProvider = previousConfig.AgentRetrievalContextValidation.PreselectedAgentProvider,
                MinimumProviderConfidence = previousConfig.AgentRetrievalContextValidation.MinimumProviderConfidence,
                NumParallelValidations = previousConfig.AgentRetrievalContextValidation.NumParallelValidations,
            },
            AssistantPluginAudit = new(x => x.AssistantPluginAudit)
            {
                RequireAuditBeforeActivation = previousConfig.AssistantPluginAudit.RequireAuditBeforeActivation,
                PreselectedProvider = previousConfig.AssistantPluginAudit.PreselectedAgentProvider,
                MinimumProviderConfidence = previousConfig.AssistantPluginAudit.MinimumProviderConfidence,
                MinimumLevel = previousConfig.AssistantPluginAudit.MinimumLevel,
                BlockActivationBelowMinimum = previousConfig.AssistantPluginAudit.BlockActivationBelowMinimum,
                AutomaticallyAuditAssistants = previousConfig.AssistantPluginAudit.AutomaticallyAuditAssistants,
                EnterpriseApprovedPlugins = previousConfig.AssistantPluginAudit.EnterpriseApprovedPlugins,
            },
            Agenda = previousConfig.Agenda,
            GrammarSpelling = previousConfig.GrammarSpelling,
            RewriteImprove = previousConfig.RewriteImprove,
            PromptOptimizer = previousConfig.PromptOptimizer,
            EMail = previousConfig.EMail,
            SlideBuilder = new(x => x.SlideBuilder)
            {
                PreselectedDocumentTemplate = slideTemplate,
                PreselectedFooterText = previousConfig.SlideBuilder.PreselectedFooterText,
                PreselectedMaxBulletPointsPerSlide = previousConfig.SlideBuilder.PreselectedMaxBulletPointsPerSlide,
                PreselectedKeepEmptyPicturePlaceholders = previousConfig.SlideBuilder.PreselectedKeepEmptyPicturePlaceholders,
                PreselectedPictureLibraryPath = previousConfig.SlideBuilder.PreselectedPictureLibraryPath,
                PreselectedLayouts = previousConfig.SlideBuilder.PreselectedLayouts,
                PreselectedTemplateSlideUses = previousConfig.SlideBuilder.PreselectedTemplateSlideUses,
                PreselectOptions = previousConfig.SlideBuilder.PreselectOptions,
                PreselectedProfile = previousConfig.SlideBuilder.PreselectedProfile,
                PreselectedProvider = previousConfig.SlideBuilder.PreselectedProvider,
                PreselectedTargetLanguage = previousConfig.SlideBuilder.PreselectedTargetLanguage,
                PreselectedOtherLanguage = previousConfig.SlideBuilder.PreselectedOtherLanguage,
                PreselectedAudienceProfile = previousConfig.SlideBuilder.PreselectedAudienceProfile,
                PreselectedAudienceAgeGroup = previousConfig.SlideBuilder.PreselectedAudienceAgeGroup,
                PreselectedAudienceOrganizationalLevel = previousConfig.SlideBuilder.PreselectedAudienceOrganizationalLevel,
                PreselectedAudienceExpertise = previousConfig.SlideBuilder.PreselectedAudienceExpertise,
                PreselectedOccasion = previousConfig.SlideBuilder.PreselectedOccasion,
                PreselectedOtherOccasion = previousConfig.SlideBuilder.PreselectedOtherOccasion,
                PreselectedImportantAspects = previousConfig.SlideBuilder.PreselectedImportantAspects,
                MinimumProviderConfidence = previousConfig.SlideBuilder.MinimumProviderConfidence,
            },
            AssistantBuilder = previousConfig.AssistantBuilder,
            VisualBriefing = previousConfig.VisualBriefing,
            BeyondFactsLab = previousConfig.BeyondFactsLab,
            ModelComparison = previousConfig.ModelComparison,
            LegalCheck = new()
            {
                PreselectOptions = previousConfig.LegalCheck.PreselectOptions,
                HideWebContentReader = previousConfig.LegalCheck.HideWebContentReader,
                PreselectWebContentReader = previousConfig.LegalCheck.PreselectWebContentReader,
                PreselectContentCleaner = previousConfig.LegalCheck.PreselectContentCleanerAgent,
                MinimumProviderConfidence = previousConfig.LegalCheck.MinimumProviderConfidence,
                PreselectedProvider = previousConfig.LegalCheck.PreselectedProvider,
                PreselectedProfile = previousConfig.LegalCheck.PreselectedProfile,
            },
            Synonyms = previousConfig.Synonyms,
            MyTasks = previousConfig.MyTasks,
            JobPostings = previousConfig.JobPostings,
            BiasOfTheDay = previousConfig.BiasOfTheDay,
            I18N = previousConfig.I18N,
            Tools = previousConfig.Tools,
        };
    }

    private static Dictionary<string, TValue> RenameManagedSettingsV6ToV7<TValue>(Dictionary<string, TValue> managedStates)
    {
        var renamedStates = new Dictionary<string, TValue>(managedStates.Count);
        foreach (var (settingName, state) in managedStates)
            renamedStates[MANAGED_SETTING_NAMES_V6_TO_V7.GetValueOrDefault(settingName, settingName)] = state;

        return renamedStates;
    }

    /// <summary>
    /// The name of the managed setting which held the path of the template of the Slide Assistant up to version V6.
    /// </summary>
    internal const string FORMER_SLIDE_TEMPLATE_SETTING_NAME = "DataSlideBuilder.TemplatePath";

    /// <summary>
    /// The name of the managed setting which holds the ID of the template of the Slide Assistant since version V7.
    /// </summary>
    internal const string SLIDE_TEMPLATE_SETTING_NAME = "DataSlideBuilder.PreselectedDocumentTemplate";

    /// <summary>
    /// Turns the path of the template of the Slide Assistant into the ID of a document template.
    /// </summary>
    /// <remarks>
    /// A template the user chose becomes a document template of their own. A value which a configuration plugin
    /// set goes back to that plugin, which sets it anew when it starts. Since version V7, a plugin only presets
    /// the template, so a lock goes away, and the plugin applies its template as a default once more, just like
    /// a default the user left as it was. A default the user changed keeps its state with the former value,
    /// which no ID equals, so that the plugin leaves the choice of the user alone. The value the user had
    /// before a plugin took the setting over becomes a document template of their own, too.
    /// </remarks>
    /// <param name="templatePath">The path of the template as version V6 stored it; empty for none.</param>
    /// <param name="documentTemplates">The document templates, which get the templates of the user.</param>
    /// <param name="nextDocumentTemplateNum">The number of the next document template.</param>
    /// <param name="managedLockedConfigurations">The locks of the managed settings, by their names since version V7.</param>
    /// <param name="managedEditableDefaults">The defaults of the managed settings, by their names since version V7.</param>
    /// <param name="managedUserValueSnapshots">The values of the user before a plugin took a setting over, by their names since version V7.</param>
    /// <returns>The ID of the document template; empty for none.</returns>
    private static string MigrateSlideTemplateV6ToV7(string templatePath, List<DocumentTemplate> documentTemplates, ref uint nextDocumentTemplateNum, Dictionary<string, Guid> managedLockedConfigurations, Dictionary<string, ManagedEditableDefaultState> managedEditableDefaults, Dictionary<string, string> managedUserValueSnapshots)
    {
        if (managedUserValueSnapshots.Remove(FORMER_SLIDE_TEMPLATE_SETTING_NAME, out var snapshot))
            managedUserValueSnapshots[SLIDE_TEMPLATE_SETTING_NAME] = JsonSerializer.Serialize(OwnDocumentTemplateOf(PathOfSnapshot(snapshot), documentTemplates, ref nextDocumentTemplateNum), SettingsManager.JSON_OPTIONS);

        if (managedLockedConfigurations.Remove(FORMER_SLIDE_TEMPLATE_SETTING_NAME))
            return string.Empty;

        if (managedEditableDefaults.Remove(FORMER_SLIDE_TEMPLATE_SETTING_NAME, out var editableDefault))
        {
            if (string.Equals(templatePath, editableDefault.LastAppliedValue, StringComparison.Ordinal))
                return string.Empty;

            managedEditableDefaults[SLIDE_TEMPLATE_SETTING_NAME] = editableDefault;
        }

        return OwnDocumentTemplateOf(templatePath, documentTemplates, ref nextDocumentTemplateNum);
    }

    /// <summary>
    /// Reads the path of a template from the snapshot of a setting, which holds it as JSON.
    /// </summary>
    /// <param name="snapshot">The JSON of the snapshot.</param>
    /// <returns>The path; empty when the snapshot holds none.</returns>
    private static string PathOfSnapshot(string snapshot)
    {
        try
        {
            return JsonSerializer.Deserialize<string>(snapshot, SettingsManager.JSON_OPTIONS) ?? string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Finds the document template of the user for a file, or adds one named after the file.
    /// </summary>
    /// <param name="path">The path of the file; empty for none.</param>
    /// <param name="documentTemplates">The document templates.</param>
    /// <param name="nextDocumentTemplateNum">The number of the next document template.</param>
    /// <returns>The ID of the document template; empty for no file.</returns>
    private static string OwnDocumentTemplateOf(string path, List<DocumentTemplate> documentTemplates, ref uint nextDocumentTemplateNum)
    {
        if (string.IsNullOrWhiteSpace(path))
            return string.Empty;

        var documentTemplate = documentTemplates.FirstOrDefault(candidate => !candidate.IsEnterpriseConfiguration && FilePathComparer.INSTANCE.Equals(candidate.FilePath, path));
        if (documentTemplate is null)
        {
            var name = Path.GetFileNameWithoutExtension(path);
            documentTemplate = new DocumentTemplate(nextDocumentTemplateNum++, DocumentTemplateIds.OfFormerSlideTemplate(path), string.IsNullOrWhiteSpace(name) ? Path.GetFileName(path) : name, path);
            documentTemplates.Add(documentTemplate);
        }

        return documentTemplate.Id;
    }

    private static Data MigrateV7ToV8(ILogger<SettingsManager> logger, DataV7 previousConfig)
    {
        //
        // Summary:
        // The tool selection of each component moved from the settings of the tools into the settings
        // of the component, so that configuration plugins manage it like every other setting of an
        // assistant. A component the user had switched the selection on for keeps showing it. A component
        // which hid it takes the new default of its settings: some assistants show it out of the box now,
        // and version V7 cannot tell a hidden selection the user chose from one nobody ever touched.
        // The workspace sidebar keeps its width in CSS pixels instead of the position of a splitter, a
        // share of the chat page. A share has no width in pixels without the window it was dragged in, so
        // the sidebar starts at its default width, which the user changes by dragging its edge.
        //

        logger.LogInformation("Migrating from v7 to v8...");
        var previousTools = previousConfig.Tools;
        var newConfig = new Data
        {
            Version = Version.V8,
            Providers = previousConfig.Providers,
            Confidence = previousConfig.Confidence,
            DataSourceSecurity = previousConfig.DataSourceSecurity,
            EmbeddingProviders = previousConfig.EmbeddingProviders,
            TranscriptionProviders = previousConfig.TranscriptionProviders,
            DataSources = previousConfig.DataSources,
            Mailboxes = previousConfig.Mailboxes,
            MailboxSettings = previousConfig.MailboxSettings,
            Profiles = previousConfig.Profiles,
            ChatTemplates = previousConfig.ChatTemplates,
            DocumentTemplates = previousConfig.DocumentTemplates,
            EnabledPlugins = previousConfig.EnabledPlugins,
            ManagedEditableDefaults = previousConfig.ManagedEditableDefaults,
            ManagedLockedConfigurations = previousConfig.ManagedLockedConfigurations,
            ManagedUserValueSnapshots = previousConfig.ManagedUserValueSnapshots,
            AssistantPluginAudits = previousConfig.AssistantPluginAudits,
            AppliedEnterpriseAssistantActivations = previousConfig.AppliedEnterpriseAssistantActivations,
            StoredDataPathsAreRelative = previousConfig.StoredDataPathsAreRelative,
            NextProviderNum = previousConfig.NextProviderNum,
            NextEmbeddingNum = previousConfig.NextEmbeddingNum,
            NextTranscriptionNum = previousConfig.NextTranscriptionNum,
            NextDataSourceNum = previousConfig.NextDataSourceNum,
            NextProfileNum = previousConfig.NextProfileNum,
            NextChatTemplateNum = previousConfig.NextChatTemplateNum,
            NextDocumentTemplateNum = previousConfig.NextDocumentTemplateNum,
            NextDocumentAnalysisPolicyNum = previousConfig.NextDocumentAnalysisPolicyNum,
            App = previousConfig.App,
            Chat = previousConfig.Chat,
            AssistantsPage = previousConfig.AssistantsPage,
            Workspace = new()
            {
                StorageBehavior = previousConfig.Workspace.StorageBehavior,
                StorageTemporaryMaintenancePolicy = previousConfig.Workspace.StorageTemporaryMaintenancePolicy,
                DisplayBehavior = previousConfig.Workspace.DisplayBehavior,
                IsSidebarVisible = previousConfig.Workspace.IsSidebarVisible,
            },
            IconFinder = previousConfig.IconFinder,
            Translation = previousConfig.Translation,
            Coding = previousConfig.Coding,
            ERI = previousConfig.ERI,
            DocumentAnalysis = previousConfig.DocumentAnalysis,
            BatchProcessing = previousConfig.BatchProcessing,
            MandatoryInformation = previousConfig.MandatoryInformation,
            TextSummarizer = previousConfig.TextSummarizer,
            SWOTAnalysis = previousConfig.SWOTAnalysis,
            TextContentCleaner = previousConfig.TextContentCleaner,
            DataSourceSelection = previousConfig.DataSourceSelection,
            RetrievalContextValidation = previousConfig.RetrievalContextValidation,
            AssistantPluginAudit = previousConfig.AssistantPluginAudit,
            ChatCompression = previousConfig.ChatCompression,
            DocumentStructureAnalysis = previousConfig.DocumentStructureAnalysis,
            DocumentTemplateFilling = previousConfig.DocumentTemplateFilling,
            Agenda = previousConfig.Agenda,
            GrammarSpelling = previousConfig.GrammarSpelling,
            RewriteImprove = previousConfig.RewriteImprove,
            PromptOptimizer = previousConfig.PromptOptimizer,
            EMail = previousConfig.EMail,
            SlideBuilder = previousConfig.SlideBuilder,
            AssistantBuilder = previousConfig.AssistantBuilder,
            VisualBriefing = previousConfig.VisualBriefing,
            BeyondFactsLab = previousConfig.BeyondFactsLab,
            ModelComparison = previousConfig.ModelComparison,
            LegalCheck = previousConfig.LegalCheck,
            Synonyms = previousConfig.Synonyms,
            MyTasks = previousConfig.MyTasks,
            JobPostings = previousConfig.JobPostings,
            BiasOfTheDay = previousConfig.BiasOfTheDay,
            I18N = previousConfig.I18N,
            Tools = new(x => x.Tools)
            {
                Settings = previousTools.Settings,
                EnableTools = previousTools.EnableTools,
                ToolApprovalMode = previousTools.ToolApprovalMode,
                ToolApprovalByToolId = previousTools.ToolApprovalByToolId,
                UserToolApprovalByToolId = previousTools.UserToolApprovalByToolId,
                AllowApprovingToolsForWholeChat = previousTools.AllowApprovingToolsForWholeChat,
                DisabledToolIds = previousTools.DisabledToolIds,
                UserDisabledToolIds = previousTools.UserDisabledToolIds,
                MinimumProviderConfidenceByToolId = previousTools.MinimumProviderConfidenceByToolId,
                LockedToolSettings = previousTools.LockedToolSettings,
                DefaultToolSettings = previousTools.DefaultToolSettings,
            },
        };

        foreach (var (componentName, toolIds) in previousTools.DefaultToolIdsByComponent)
        {
            if (Enum.TryParse<AIStudio.Tools.Components>(componentName, out var component) && component.GetToolSelection(newConfig).Preselection is { } preselection)
                preselection.PreselectedToolIds = toolIds;
            else
                logger.LogWarning("Dropped the preselected tools of '{ComponentName}', which has no tool selection.", componentName);
        }

        foreach (var componentName in previousTools.VisibleToolSelectionComponents)
        {
            if (!Enum.TryParse<AIStudio.Tools.Components>(componentName, out var component))
            {
                logger.LogWarning("Dropped the visible tool selection of the unknown component '{ComponentName}'.", componentName);
                continue;
            }

            //
            // Version V7 offered the switch only to components which now hold ShowToolSelection. For any other
            // component, the entry never meant anything, e.g., for the chat, which always shows its tools, or for the
            // batch processing, which chooses them in a field of its own. Dropping it changes nothing:
            //
            if (component.GetToolSelection(newConfig).Visibility is { } visibility)
                visibility.ShowToolSelection = true;
        }

        return newConfig;
    }
}