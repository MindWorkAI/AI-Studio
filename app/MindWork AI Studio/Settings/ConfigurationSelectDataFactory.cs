using AIStudio.Assistants.Agenda;
using AIStudio.Assistants.Coding;
using AIStudio.Assistants.IconFinder;
using AIStudio.Assistants.RewriteImprove;
using AIStudio.Assistants.SlideBuilder;
using AIStudio.Assistants.TextSummarizer;
using AIStudio.Assistants.EMail;
using AIStudio.Provider;
using AIStudio.AIOperations.PluginAudit;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Rust;

using WritingStylesRewrite = AIStudio.Assistants.RewriteImprove.WritingStyles;
using WritingStylesEMail = AIStudio.Assistants.EMail.WritingStyles;

namespace AIStudio.Settings;

/// <summary>
/// A static factory class to get the lists of selectable values.
/// </summary>
public static class ConfigurationSelectDataFactory
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ConfigurationSelectDataFactory).Namespace, nameof(ConfigurationSelectDataFactory));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ConfigurationSelectDataFactory).Namespace, nameof(ConfigurationSelectDataFactory));
    
    public static IEnumerable<ConfigurationSelectData<LangBehavior>> GetLangBehaviorData()
    {
        foreach (var behavior in Enum.GetValues<LangBehavior>())
            yield return new(behavior.Name, behavior);
    }
    
    public static IEnumerable<ConfigurationSelectData<AssistantStartMode>> GetAssistantStartModeData()
    {
        foreach (var startMode in Enum.GetValues<AssistantStartMode>())
            yield return new(startMode.Name, startMode);
    }

    public static IEnumerable<ConfigurationSelectData<Guid>> GetLanguagesData()
    {
        foreach (var runningPlugin in PluginFactory.RunningPlugins)
        {
            if(runningPlugin is ILanguagePlugin languagePlugin)
                yield return new(languagePlugin.LangName, runningPlugin.Id);
        }
    }
    
    public static IEnumerable<ConfigurationSelectData<AssistantOfferBehavior>> GetAssistantOfferBehaviorData()
    {
        yield return new(TB("""Keep offering me the assistants, e.g., in the "Send to ..." menu"""), AssistantOfferBehavior.KEEP_OFFERING);
        yield return new(TB("""Treat the assistants as if they did not exist, e.g., not in the "Send to ..." menu"""), AssistantOfferBehavior.TREAT_AS_ABSENT);
    }

    public static IEnumerable<ConfigurationSelectData<AssistantInputsWhenLeaving>> GetAssistantInputsWhenLeavingData()
    {
        yield return new(TB("Keep my inputs and the last result until I reset the assistant or quit AI Studio"), AssistantInputsWhenLeaving.KEEP_INPUTS);
        yield return new(TB("Reset the assistant, so that it starts anew next time"), AssistantInputsWhenLeaving.DISCARD_INPUTS);
    }

    public static IEnumerable<ConfigurationSelectData<LoadingChatProviderBehavior>> GetLoadingChatProviderBehavior()
    {
        yield return new(TB("When possible, use the LLM provider which was used for each chat in the first place"), LoadingChatProviderBehavior.USE_CHAT_PROVIDER_IF_AVAILABLE);
        yield return new(TB("Use the latest LLM provider, which was used before; use the default chat provider initially"), LoadingChatProviderBehavior.ALWAYS_USE_LATEST_CHAT_PROVIDER);
        yield return new(TB("Always use the default chat provider when loading chats"), LoadingChatProviderBehavior.ALWAYS_USE_DEFAULT_CHAT_PROVIDER);
    }
    
    public static IEnumerable<ConfigurationSelectData<ContextWindowFullBehavior>> GetContextWindowFullBehaviorData()
    {
        yield return new(TB("Ask me what to do"), ContextWindowFullBehavior.ASK);
        yield return new(TB("Compress automatically and continue in a new chat"), ContextWindowFullBehavior.COMPRESS_INTO_NEW_CHAT);
        yield return new(TB("Compress automatically and replace the earlier messages"), ContextWindowFullBehavior.COMPRESS_AND_REPLACE);
        yield return new(TB("Send the message without asking"), ContextWindowFullBehavior.SEND_WITHOUT_ASKING);
    }

    public static IEnumerable<ConfigurationSelectData<AddChatProviderBehavior>> GetAddChatProviderBehavior()
    {
        yield return new(TB("Use the latest LLM provider, which was used before; use the default chat provider initially"), AddChatProviderBehavior.ADDED_CHATS_USE_LATEST_PROVIDER);
        yield return new(TB("Always use the default chat provider for new chats"), AddChatProviderBehavior.ADDED_CHATS_USE_DEFAULT_PROVIDER);
    }
    
    public static IEnumerable<ConfigurationSelectData<SendBehavior>> GetSendBehaviorData()
    {
        yield return new(TA("No key is sending the input"), SendBehavior.NO_KEY_IS_SENDING);
        yield return new(TB("Modifier key + enter is sending the input"), SendBehavior.MODIFER_ENTER_IS_SENDING);
        yield return new(TB("Enter is sending the input"), SendBehavior.ENTER_IS_SENDING);
    }
    
    public static IEnumerable<ConfigurationSelectData<UpdateInterval>> GetUpdateIntervalData()
    {
        yield return new(TB("No automatic update checks"), UpdateInterval.NO_CHECK);
        yield return new(TB("Once at startup"), UpdateInterval.ONCE_STARTUP);
        yield return new(TB("Check every hour"), UpdateInterval.HOURLY);
        yield return new(TB("Check every day"), UpdateInterval.DAILY);
        yield return new (TB("Check every week"), UpdateInterval.WEEKLY);
    }

    public static IEnumerable<ConfigurationSelectData<UpdateInterval>> GetManagedUpdateIntervalData(UpdateInterval currentValue)
    {
        if (currentValue is UpdateInterval.DISABLE_UPDATES)
            yield return new(TA("Updates disabled by your organization"), UpdateInterval.DISABLE_UPDATES);

        foreach (var option in GetUpdateIntervalData())
            yield return option;
    }

    public static IEnumerable<ConfigurationSelectData<UpdateInstallation>> GetUpdateBehaviourData()
    {
        yield return new(TB("Install updates manually"), UpdateInstallation.MANUAL);
        yield return new(TB("Install updates automatically"), UpdateInstallation.AUTOMATIC);
    }
    
    public static IEnumerable<ConfigurationSelectData<WorkspaceStorageBehavior>> GetWorkspaceStorageBehaviorData()
    {
        yield return new(TB("Disable workspaces"), WorkspaceStorageBehavior.DISABLE_WORKSPACES);
        yield return new(TB("Store chats automatically"), WorkspaceStorageBehavior.STORE_CHATS_AUTOMATICALLY);
        yield return new(TB("Store chats manually"), WorkspaceStorageBehavior.STORE_CHATS_MANUALLY);
    }
    
    public static IEnumerable<ConfigurationSelectData<WorkspaceStorageTemporaryMaintenancePolicy>> GetWorkspaceStorageTemporaryMaintenancePolicyData()
    {
        yield return new(TB("No automatic maintenance for disappearing chats; old chats will never be deleted"), WorkspaceStorageTemporaryMaintenancePolicy.NO_AUTOMATIC_MAINTENANCE);
        yield return new(TB("Delete disappearing chats older than 7 days"), WorkspaceStorageTemporaryMaintenancePolicy.DELETE_OLDER_THAN_7_DAYS);
        yield return new(TB("Delete disappearing chats older than 30 days"), WorkspaceStorageTemporaryMaintenancePolicy.DELETE_OLDER_THAN_30_DAYS);
        yield return new(TB("Delete disappearing chats older than 90 days"), WorkspaceStorageTemporaryMaintenancePolicy.DELETE_OLDER_THAN_90_DAYS);
        yield return new(TB("Delete disappearing chats older than 180 days"), WorkspaceStorageTemporaryMaintenancePolicy.DELETE_OLDER_THAN_180_DAYS);
        yield return new(TB("Delete disappearing chats older than 1 year"), WorkspaceStorageTemporaryMaintenancePolicy.DELETE_OLDER_THAN_365_DAYS);
    }
    
    public static IEnumerable<ConfigurationSelectData<WorkspaceDisplayBehavior>> GetWorkspaceDisplayBehaviorData()
    {
        yield return new(TB("Toggle the overlay: the chat uses all the space, workspaces are temporarily shown"), WorkspaceDisplayBehavior.TOGGLE_OVERLAY);
        yield return new(TB("Toggle the sidebar: show the workspaces next to the chat when desired"), WorkspaceDisplayBehavior.TOGGLE_SIDEBAR);
        yield return new(TB("Sidebar is always visible: show the workspaces next to the chat all the time"), WorkspaceDisplayBehavior.SIDEBAR_ALWAYS_VISIBLE);
    }

    public static IEnumerable<ConfigurationSelectData<PreviewVisibility>> GetPreviewVisibility()
    {
        yield return new(TB("All preview features are hidden"), PreviewVisibility.NONE);
        yield return new(TB("Also show features ready for release; these should be stable"), PreviewVisibility.RELEASE_CANDIDATE);
        yield return new(TB("Also show features in beta: these are almost ready for release; expect some bugs"), PreviewVisibility.BETA);
        yield return new(TB("Also show features in alpha: these are in development; expect bugs and missing features"), PreviewVisibility.ALPHA);
        yield return new(TB("Show also prototype features: these are works in progress; expect bugs and missing features"), PreviewVisibility.PROTOTYPE);
        yield return new(TB("Show also experimental features: these are experimental; expect bugs, missing features, many changes"), PreviewVisibility.EXPERIMENTAL);
    }
    
    public static IEnumerable<ConfigurationSelectData<PreviewFeatures>> GetPreviewFeaturesData(SettingsManager settingsManager)
    {
        foreach (var source in settingsManager.ConfigurationData.App.PreviewVisibility.GetPreviewFeatures().Where(x => !x.IsReleased))
            yield return new(source.PreviewDescription, source);
    }
    
    public static IEnumerable<ConfigurationSelectData<SendToChatDataSourceBehavior>> GetSendToChatDataSourceBehaviorData()
    {
        foreach (var behavior in Enum.GetValues<SendToChatDataSourceBehavior>())
            yield return new(behavior.Description, behavior);
    }
    
    public static IEnumerable<ConfigurationSelectData<NavBehavior>> GetNavBehaviorData()
    {
        yield return new(TB("Navigation expands on mouse hover"), NavBehavior.EXPAND_ON_HOVER);
        yield return new(TB("Navigation never expands, but there are tooltips"), NavBehavior.NEVER_EXPAND_USE_TOOLTIPS);
        yield return new(TB("Navigation never expands, no tooltips"), NavBehavior.NEVER_EXPAND_NO_TOOLTIPS);
        yield return new(TB("Always expand navigation"), NavBehavior.ALWAYS_EXPAND);
    }

    public static IEnumerable<ConfigurationSelectData<StartPage>> GetStartPageData()
    {
        yield return new(TB("Welcome"), StartPage.HOME);
        yield return new(TB("Chat"), StartPage.CHAT);
        yield return new(TB("Assistants"), StartPage.ASSISTANTS);
        yield return new(TB("Information"), StartPage.INFORMATION);
        yield return new(TB("Plugins"), StartPage.PLUGINS);
        yield return new(TB("Supporters"), StartPage.SUPPORTERS);
        yield return new(TB("Settings"), StartPage.SETTINGS);
    }

    /// <summary>
    /// The interface sizes a screen offers.
    /// </summary>
    /// <param name="offerAppDefault">Whether to offer the app default, which only differs from the system scaling on the screen of a laptop.</param>
    public static IEnumerable<ConfigurationSelectData<InterfaceSize>> GetInterfaceSizeData(bool offerAppDefault)
    {
        yield return new(TB("System scaling"), InterfaceSize.SYSTEM_SCALING);
        if (offerAppDefault)
            yield return new(TB("App default"), InterfaceSize.APP_DEFAULT);

        yield return new(TB("Custom"), InterfaceSize.CUSTOM);
    }

    public static IEnumerable<ConfigurationSelectData<IconSources>> GetIconSourcesData()
    {
        foreach (var source in Enum.GetValues<IconSources>())
            yield return new(source.Name, source);
    }
    
    public static IEnumerable<ConfigurationSelectData<CommonLanguages>> GetCommonLanguagesData()
    {
        foreach (var language in Enum.GetValues<CommonLanguages>())
            yield return new(language.Name, language);
    }
    
    public static IEnumerable<ConfigurationSelectData<CommonLanguages>> GetCommonLanguagesTranslationData()
    {
        foreach (var language in Enum.GetValues<CommonLanguages>())
            if(language is CommonLanguages.AS_IS)
                yield return new(TB("Not yet specified"), language);
            else
                yield return new(language.Name, language);
    }
    
    public static IEnumerable<ConfigurationSelectData<CommonLanguages>> GetCommonLanguagesOptionalData()
    {
        foreach (var language in Enum.GetValues<CommonLanguages>())
            if(language is CommonLanguages.AS_IS)
                yield return new(TB("Do not specify the language"), language);
            else
                yield return new(language.Name, language);
    }
    
    public static IEnumerable<ConfigurationSelectData<CommonCodingLanguages>> GetCommonCodingLanguagesData()
    {
        foreach (var language in Enum.GetValues<CommonCodingLanguages>())
            yield return new(language.Name, language);
    }
    
    public static IEnumerable<ConfigurationSelectData<Complexity>> GetComplexityData()
    {
        foreach (var complexity in Enum.GetValues<Complexity>())
            yield return new(complexity.Name, complexity);
    }
    
    public static IEnumerable<ConfigurationSelectData<NumberParticipants>> GetNumberParticipantsData()
    {
        foreach (var number in Enum.GetValues<NumberParticipants>())
            yield return new(number.Name, number);
    }
    
    public static IEnumerable<ConfigurationSelectData<WritingStylesRewrite>> GetWritingStyles4RewriteData()
    {
        foreach (var style in Enum.GetValues<WritingStylesRewrite>())
            yield return new(style.Name, style);
    }
    
    public static IEnumerable<ConfigurationSelectData<WritingStylesEMail>> GetWritingStyles4EMailData()
    {
        foreach (var style in Enum.GetValues<WritingStylesEMail>())
            yield return new(style.Name, style);
    }
    
    public static IEnumerable<ConfigurationSelectData<SentenceStructure>> GetSentenceStructureData()
    {
        foreach (var voice in Enum.GetValues<SentenceStructure>())
            yield return new(voice.Name, voice);
    }

    public static IEnumerable<ConfigurationSelectData<AudienceProfile>> GetSlideBuilderAudienceProfileData()
    {
        foreach (var profile in Enum.GetValues<AudienceProfile>())
            yield return new(profile.Name, profile);
    }

    public static IEnumerable<ConfigurationSelectData<AudienceAgeGroup>> GetSlideBuilderAudienceAgeGroupData()
    {
        foreach (var ageGroup in Enum.GetValues<AudienceAgeGroup>())
            yield return new(ageGroup.Name, ageGroup);
    }

    public static IEnumerable<ConfigurationSelectData<AudienceOrganizationalLevel>> GetSlideBuilderAudienceOrganizationalLevelData()
    {
        foreach (var level in Enum.GetValues<AudienceOrganizationalLevel>())
            yield return new(level.Name, level);
    }

    public static IEnumerable<ConfigurationSelectData<AudienceExpertise>> GetSlideBuilderAudienceExpertiseData()
    {
        foreach (var expertise in Enum.GetValues<AudienceExpertise>())
            yield return new(expertise.Name, expertise);
    }

    public static IEnumerable<ConfigurationSelectData<PresentationOccasion>> GetSlideBuilderOccasionData()
    {
        foreach (var occasion in Enum.GetValues<PresentationOccasion>())
            yield return new(occasion.Name, occasion);
    }

    public static IEnumerable<ConfigurationSelectData<string>> GetProfilesData(IEnumerable<Profile> profiles)
    {
        foreach (var profile in profiles.GetAllProfiles())
            yield return new(profile.GetSafeName(), profile.Id);
    }

    public static IEnumerable<ConfigurationSelectData<ProfilePreselection>> GetComponentProfilesData(IEnumerable<Profile> profiles)
    {
        yield return new(TB("Use app default profile"), ProfilePreselection.AppDefault);
        yield return new(Profile.NO_PROFILE.GetSafeName(), ProfilePreselection.NoProfile);

        foreach (var profile in profiles)
            yield return new(profile.GetSafeName(), ProfilePreselection.Specific(profile.Id));
    }

    public static IEnumerable<ConfigurationSelectData<string>> GetTranscriptionProvidersData(IEnumerable<TranscriptionProvider> transcriptionProviders)
    {
        foreach (var provider in transcriptionProviders)
            yield return new(provider.Name, provider.Id);
    }
    
    public static IEnumerable<ConfigurationSelectData<string>> GetChatTemplatesData(IEnumerable<ChatTemplate> chatTemplates)
    {
        foreach (var chatTemplate in chatTemplates.GetAllChatTemplates())
            yield return new(chatTemplate.GetSafeName(), chatTemplate.Id);
    }

    /// <summary>
    /// Returns the format templates of a kind to choose from, by the paths of their files.
    /// </summary>
    /// <remarks>
    /// A choice is stored as the path of the file, as the Slide Assistant has always stored its
    /// template, so that configuration plugins which state the path of a template keep working.
    /// The first entry chooses no template. A path which no format template of the kind names,
    /// e.g., the template of an organization which only its configuration plugin states, or one
    /// whose format template was deleted, stays as an entry of its own, named after its file:
    /// nothing changes behind the back of the user. Paths which name the same file, e.g., in another
    /// case of letters on Windows, are one entry, see FilePathComparer; the entry of the current
    /// choice keeps its spelling, so that a select finds it among the entries.
    /// </remarks>
    /// <param name="formatTemplates">The format templates, e.g., those of the settings.</param>
    /// <param name="kind">The kind of template, one of the children of FileTypes.FORMAT_TEMPLATE.</param>
    /// <param name="currentPath">The path chosen now; empty for no template.</param>
    /// <returns>The entries, each with the path of its file as its value; an empty path for no template.</returns>
    public static IEnumerable<ConfigurationSelectData<string>> GetFormatTemplatesData(IEnumerable<FormatTemplate> formatTemplates, FileTypeFilter kind, string currentPath)
    {
        yield return new(TB("No template"), string.Empty);

        var listedPaths = new HashSet<string>(FilePathComparer.INSTANCE) { string.Empty };
        foreach (var formatTemplate in formatTemplates.Serving(kind))
            if (listedPaths.Add(formatTemplate.FilePath))
                yield return new(formatTemplate.Name, FilePathComparer.INSTANCE.Equals(formatTemplate.FilePath, currentPath) ? currentPath : formatTemplate.FilePath);

        if (!string.IsNullOrWhiteSpace(currentPath) && listedPaths.Add(currentPath))
            yield return new(Path.GetFileName(currentPath), currentPath);
    }

    /// <summary>
    /// Returns the format templates of a kind to choose from, by their IDs.
    /// </summary>
    /// <remarks>
    /// The first entry chooses no template. An ID which names no format template of the kind, e.g., of a template
    /// the user deleted, counts as no template: whoever reads the choice finds no template for it.
    /// </remarks>
    /// <param name="formatTemplates">The format templates, e.g., those of the settings.</param>
    /// <param name="kind">The kind of template, one of the children of FileTypes.FORMAT_TEMPLATE.</param>
    /// <returns>The entries, each with the ID of its template as its value; an empty ID for no template.</returns>
    public static IEnumerable<ConfigurationSelectData<string>> GetFormatTemplatesData(IEnumerable<FormatTemplate> formatTemplates, FileTypeFilter kind)
    {
        yield return new(TB("No template"), string.Empty);
        foreach (var formatTemplate in formatTemplates.Serving(kind))
            yield return new(formatTemplate.Name, formatTemplate.Id);
    }
    
    public static IEnumerable<ConfigurationSelectData<ConfidenceSchemes>> GetConfidenceSchemesData()
    {
        foreach (var scheme in Enum.GetValues<ConfidenceSchemes>())
            yield return new(scheme.ListDescription, scheme);
    }
    
    public static IEnumerable<ConfigurationSelectData<ConfidenceLevel>> GetConfidenceLevelsData(SettingsManager settingsManager, bool restrictToGlobalMinimum = false)
    {
        var minimumLevel = ConfidenceLevel.NONE;
        if(restrictToGlobalMinimum && settingsManager.ConfigurationData.Confidence is { EnforceGlobalMinimumConfidence: true, GlobalMinimumConfidence: not ConfidenceLevel.NONE and not ConfidenceLevel.UNKNOWN })
            minimumLevel = settingsManager.ConfigurationData.Confidence.GlobalMinimumConfidence;
        
        foreach (var level in Enum.GetValues<ConfidenceLevel>())
        {
            if(level is ConfidenceLevel.NONE)
                yield return new(TB("No minimum confidence level chosen"), level);
            
            if(level < minimumLevel)
                continue;
            
            switch (level)
            {
                case ConfidenceLevel.NONE:
                case ConfidenceLevel.UNKNOWN:
                    continue;
                
                default:
                    yield return new(level.Name, level);
                    break;
            }
        }
    }

    /// <summary>
    /// Gets the minimum confidence levels the BeyondFacts Lab offers: none below its floor.
    /// </summary>
    /// <param name="settingsManager">The settings, whose enforced global minimum may lift the floor.</param>
    public static IEnumerable<ConfigurationSelectData<ConfidenceLevel>> GetBeyondFactsLabConfidenceLevelsData(SettingsManager settingsManager)
    {
        var minimumLevel = DataBeyondFactsLab.MINIMUM_CONFIDENCE_FLOOR;
        if (settingsManager.ConfigurationData.Confidence is { EnforceGlobalMinimumConfidence: true } && settingsManager.ConfigurationData.Confidence.GlobalMinimumConfidence > minimumLevel)
            minimumLevel = settingsManager.ConfigurationData.Confidence.GlobalMinimumConfidence;

        foreach (var level in Enum.GetValues<ConfidenceLevel>())
            if (level >= minimumLevel)
                yield return new(level.Name, level);
    }

    public static IEnumerable<ConfigurationSelectData<AddressForm>> GetAddressFormData()
    {
        foreach (var addressForm in Enum.GetValues<AddressForm>())
            yield return new(addressForm.Name, addressForm);
    }

    public static IEnumerable<ConfigurationSelectData<ConfidenceLevel>> GetDataSourceConfidenceLevelsData()
    {
        foreach (var level in Enum.GetValues<ConfidenceLevel>())
        {
            if (level is ConfidenceLevel.NONE)
                continue;

            yield return new(level.Name, level);
        }
    }

    public static IEnumerable<ConfigurationSelectData<ConfidenceLevel>> GetMailboxConfidenceLevelsData()
    {
        foreach (var level in Enum.GetValues<ConfidenceLevel>())
        {
            if (!level.IsAllowedMailboxConfidence)
                continue;

            yield return new(level.Name, level);
        }
    }

    public static IEnumerable<ConfigurationSelectData<MailboxTransportSecurity>> GetMailboxTransportSecurityData()
    {
        foreach (var transportSecurity in Enum.GetValues<MailboxTransportSecurity>())
        {
            if (transportSecurity is MailboxTransportSecurity.UNKNOWN)
                continue;

            yield return new(transportSecurity.Name, transportSecurity);
        }
    }

    public static IEnumerable<ConfigurationSelectData<MailboxMaxAge>> GetMailboxMaxAgeData()
    {
        foreach (var maxAge in Enum.GetValues<MailboxMaxAge>())
            yield return new(maxAge.Name, maxAge);
    }

    /// <summary>
    /// The restrictions a mailbox or a data source may have.
    /// </summary>
    /// <param name="minimumRestriction">The least strict restriction allowed, see DataMailboxes.MinimumOutboundDataRestriction and DataSourceOutboundDataExtensions.GetMinimumOutboundDataRestriction.</param>
    public static IEnumerable<ConfigurationSelectData<OutboundDataRestriction>> GetOutboundDataRestrictionData(OutboundDataRestriction minimumRestriction)
    {
        foreach (var restriction in Enum.GetValues<OutboundDataRestriction>())
            if (restriction.StricterOf(minimumRestriction) == restriction)
                yield return new(restriction.Name, restriction);
    }

    public static IEnumerable<ConfigurationSelectData<Themes>> GetThemesData()
    {
        foreach (var theme in Enum.GetValues<Themes>())
            yield return new(theme.Name, theme);
    }

    public static IEnumerable<ConfigurationSelectData<PluginAuditLevel>> GetAssistantAuditLevelsData()
    {
        foreach (var level in Enum.GetValues<PluginAuditLevel>())
        {
            if (level == PluginAuditLevel.UNKNOWN)
                continue;

            yield return new(level.Name, level);
        }
    }

    public static IEnumerable<ConfigurationSelectData<TranscriptionOpusBitrate>> GetTranscriptionOpusBitrateData()
    {
        foreach (var bitrate in Enum.GetValues<TranscriptionOpusBitrate>())
        {
            yield return new(bitrate.Name, bitrate);
        }
    }

    public static IEnumerable<ConfigurationSelectData<EnterpriseEncryptionFormat>> GetEnterpriseEncryptionFormatData()
    {
        yield return new(TB("Compatible with all versions of AI Studio"), EnterpriseEncryptionFormat.V1);
        yield return new(TB("Protected against wrong encryption secrets, needs AI Studio v26.10.1 or newer"), EnterpriseEncryptionFormat.V2);
    }
}
