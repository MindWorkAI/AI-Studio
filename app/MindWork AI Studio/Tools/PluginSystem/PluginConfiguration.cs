using System.Globalization;
using System.Linq.Expressions;
using System.Numerics;

using AIStudio.Agents.Harnesses;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;

using Lua;

namespace AIStudio.Tools.PluginSystem;

public sealed class PluginConfiguration(bool isInternal, LuaState state, PluginType type) : PluginBase(isInternal, state, type), ILivePluginContentSource
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(PluginConfiguration).Namespace, nameof(PluginConfiguration));
    private static readonly ILogger LOG = Program.LOGGER_FACTORY.CreateLogger(nameof(PluginConfiguration));

    private const string MINIMUM_PROVIDER_CONFIDENCE_SETTING = "DataTools.MinimumProviderConfidenceByToolId";
    private const string AGENT_ROLE_PROVIDERS_SETTING = "DataAgentMode.ProviderByRole";

    private List<PluginConfigurationObject> configObjects = [];
    private List<DataMandatoryInfo> mandatoryInfos = [];
    private List<DataIntroduction> introductions = [];
    private List<DataMailboxProvider> mailboxProviders = [];
    private List<DataUserAPIKeyPrompt> userAPIKeyPrompts = [];

    /// <summary>
    /// The list of configuration objects. Configuration objects are, e.g., providers or chat templates. 
    /// </summary>
    public IEnumerable<PluginConfigurationObject> ConfigObjects => this.configObjects;

    /// <summary>
    /// The list of mandatory infos provided by this configuration plugin.
    /// Mandatory infos are live plugin content and are not persisted to ConfigurationData.
    /// </summary>
    public IReadOnlyList<DataMandatoryInfo> MandatoryInfos => this.mandatoryInfos;

    /// <summary>
    /// The list of introductions provided by this configuration plugin.
    /// Introductions are live plugin content and are not persisted to ConfigurationData.
    /// </summary>
    public IReadOnlyList<DataIntroduction> Introductions => this.introductions;

    /// <summary>
    /// The mail servers this configuration plugin offers for new mailboxes.
    /// Mail servers are live plugin content and are not persisted to ConfigurationData.
    /// </summary>
    public IReadOnlyList<DataMailboxProvider> MailboxProviders => this.mailboxProviders;

    /// <summary>
    /// What this configuration plugin tells the user while AI Studio asks for the API key of its providers;
    /// at most one entry. The prompt is live plugin content and is not persisted to ConfigurationData.
    /// </summary>
    public IReadOnlyList<DataUserAPIKeyPrompt> UserAPIKeyPrompts => this.userAPIKeyPrompts;

    /// <summary>
    /// True/false when explicitly configured in the plugin, otherwise null.
    /// </summary>
    public bool? DeployedUsingConfigServer { get; } = ReadDeployedUsingConfigServer(state);

    /// <summary>
    /// The priority of this configuration plugin. Defaults to zero when the plugin declares none.
    /// </summary>
    /// <remarks>
    /// Configuration plugins with a higher priority are applied later and therefore win when two of
    /// them manage the same setting or define the same configuration object. This lets an
    /// organization deploy one base configuration for everybody and additional configurations which
    /// refine it, e.g. per department.
    /// </remarks>
    public int Priority { get; } = ReadPriority(state);

    /// <summary>
    /// How many settings this configuration plugin declares.
    /// </summary>
    /// <remarks>
    /// This counts the entries of the Lua SETTINGS table, without the <c>.AllowUserOverride</c>
    /// companions. We need it for the import preview: a dry run does not lock anything, so the
    /// number of settings the plugin would take over cannot be read from the managed configuration
    /// at that point.
    /// </remarks>
    public int DeclaredSettingsCount { get; private set; }
    
    public async Task InitializeAsync(bool dryRun)
    {
        if(!this.TryProcessConfiguration(dryRun, out var issue))
            this.PluginIssues.Add(issue);

        if (!dryRun)
        {
            await PluginConfigurationObject.SyncManagedTokenizersAsync(this.Id, this.PluginPath, this.configObjects);

            // Store any decrypted API keys from enterprise configuration in the OS keyring:
            await StoreEnterpriseApiKeysAsync();
            await StoreEnterpriseSecretsAsync();

            //
            // The settings are not stored here: PluginFactory.LoadAll does that once, after all
            // plugins have started. Storing them per configuration plugin wrote the whole settings
            // file again for each one, which made the start of every further plugin wait for it.
            //
        }
    }

    /// <summary>
    /// Stores any pending enterprise secrets in the OS keyring.
    /// </summary>
    private static async Task StoreEnterpriseSecretsAsync()
    {
        var pendingSecrets = PendingEnterpriseSecrets.GetAndClear();
        if (pendingSecrets.Count == 0)
            return;

        LOG.LogInformation($"Storing {pendingSecrets.Count} enterprise secret(s) in the OS keyring.");
        var rustService = Program.SERVICE_PROVIDER.GetRequiredService<RustService>();
        foreach (var pendingSecret in pendingSecrets)
        {
            try
            {
                var secretId = new TemporarySecretId(pendingSecret.SecretId, pendingSecret.SecretName);
                var result = await rustService.SetSecret(secretId, pendingSecret.SecretData, pendingSecret.StoreType);

                if (result.Success)
                    LOG.LogDebug($"Successfully stored enterprise secret for '{pendingSecret.SecretName}' in the OS keyring.");
                else
                    LOG.LogWarning($"Failed to store enterprise secret for '{pendingSecret.SecretName}': {result.Issue}");
            }
            catch (Exception ex)
            {
                LOG.LogError(ex, $"Exception while storing enterprise secret for '{pendingSecret.SecretName}'.");
            }
        }
    }

    /// <summary>
    /// Stores any pending enterprise API keys in the OS keyring.
    /// </summary>
    private static async Task StoreEnterpriseApiKeysAsync()
    {
        var pendingKeys = PendingEnterpriseApiKeys.GetAndClear();
        if (pendingKeys.Count == 0)
            return;

        LOG.LogInformation($"Storing {pendingKeys.Count} enterprise API key(s) in the OS keyring.");
        var rustService = Program.SERVICE_PROVIDER.GetRequiredService<RustService>();
        foreach (var pendingKey in pendingKeys)
        {
            try
            {
                // Create a temporary secret ID object for storing the key:
                var secretId = new TemporarySecretId(pendingKey.SecretId, pendingKey.SecretName);
                var result = await rustService.SetAPIKey(secretId, pendingKey.ApiKey, pendingKey.StoreType);

                if (result.Success)
                    LOG.LogDebug($"Successfully stored enterprise API key for '{pendingKey.SecretName}' in the OS keyring.");
                else
                    LOG.LogWarning($"Failed to store enterprise API key for '{pendingKey.SecretName}': {result.Issue}");
            }
            catch (Exception ex)
            {
                LOG.LogError(ex, $"Exception while storing enterprise API key for '{pendingKey.SecretName}'.");
            }
        }
    }

    /// <summary>
    /// Temporary implementation of ISecretId for storing enterprise API keys.
    /// </summary>
    private sealed record TemporarySecretId(string SecretId, string SecretName) : ISecretId;

    private static bool? ReadDeployedUsingConfigServer(LuaState state)
    {
        if (state.Environment["DEPLOYED_USING_CONFIG_SERVER"].TryRead<bool>(out var deployedUsingConfigServer))
            return deployedUsingConfigServer;

        return null;
    }

    private static int ReadPriority(LuaState state)
    {
        if (state.Environment["PRIORITY"].TryRead<int>(out var priority))
            return priority;

        return 0;
    }

    /// <summary>
    /// Counts the settings a configuration plugin declares, ignoring the <c>.AllowUserOverride</c>
    /// companion keys: those refine a setting instead of adding one.
    /// </summary>
    private static int CountDeclaredSettings(LuaTable settingsTable)
    {
        const string USER_OVERRIDE_SUFFIX = ".AllowUserOverride";

        var count = 0;
        var previousKey = LuaValue.Nil;
        while (settingsTable.TryGetNext(previousKey, out var pair))
        {
            previousKey = pair.Key;
            if (pair.Key.TryRead<string>(out var settingName) && !settingName.EndsWith(USER_OVERRIDE_SUFFIX, StringComparison.Ordinal))
                count++;
        }

        return count;
    }

    /// <summary>
    /// Tries to initialize the UI text content of the plugin.
    /// </summary>
    /// <param name="dryRun">When true, the method will not apply any changes but only check if the configuration can be read.</param>
    /// <param name="message">The error message, when the UI text content could not be read.</param>
    /// <returns>True, when the UI text content could be read successfully.</returns>
    private bool TryProcessConfiguration(bool dryRun, out string message)
    {
        this.configObjects.Clear();
        this.mandatoryInfos.Clear();
        this.introductions.Clear();
        this.mailboxProviders.Clear();
        this.userAPIKeyPrompts.Clear();

        // Ensure that the main CONFIG table exists and is a valid Lua table:
        if (!this.State.Environment["CONFIG"].TryRead<LuaTable>(out var mainTable))
        {
            message = TB("The CONFIG table does not exist or is not a valid table.");
            return false;
        }
        
        // Check for the main SETTINGS table:
        if (!mainTable.TryGetValue("SETTINGS", out var settingsValue) || !settingsValue.TryRead<LuaTable>(out var settingsTable))
        {
            message = TB("The SETTINGS table does not exist or is not a valid table.");
            return false;
        }

        // Compatibility shim, remove after 2027-05-26, see FormerSettingNames. Everything below reads the
        // settings under their current names only:
        settingsTable = FormerSettingNames.Resolve(settingsTable, this.Name, !dryRun);

        // Compatibility shim, remove after 2027-05-31, see FormerSlideTemplatePath. Everything below reads the
        // template of the Slide Assistant as the ID of a document template only:
        FormerSlideTemplatePath.Resolve(ref mainTable, ref settingsTable, this.Id, this.Name, this.PluginPath, !dryRun);

        if (!TryValidateMinimumProviderConfidenceConfiguration(settingsTable, out message))
            return false;

        if (!TryValidateToolApprovalConfiguration(settingsTable, out message))
            return false;

        this.DeclaredSettingsCount = CountDeclaredSettings(settingsTable);
        
        // Config: check for updates, and if so, how often?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.UpdateInterval, this.Id, settingsTable, dryRun);
        
        // Config: how should updates be installed?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.UpdateInstallation, this.Id, settingsTable, dryRun);

        // Config: what should be the start page?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.StartPage, this.Id, settingsTable, dryRun);

        // Config: save energy while the AI streams its answers?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.IsSavingEnergy, this.Id, settingsTable, dryRun);

        // Config: how should the texts address the user?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.AddressForm, this.Id, settingsTable, dryRun);

        // Config: show prompt-injection alert dialogs?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.ShowPromptInjectionAlert, this.Id, settingsTable, dryRun);

        // Config: list possible prompt injections below answers?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.ShowPromptInjectionsBelowAnswers, this.Id, settingsTable, dryRun);

        // Config: how does the AI get images?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.ImageInputMode, this.Id, settingsTable, dryRun);

        // Config: show built-in introduction on the home page?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.ShowIntroduction, this.Id, settingsTable, dryRun);

        // Config: show quick start guide on the home page?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.ShowQuickStartGuide, this.Id, settingsTable, dryRun);

        // Config: show last changelog on the home page?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.ShowLastChangelog, this.Id, settingsTable, dryRun);

        // Config: show vision panel on the home page?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.ShowVision, this.Id, settingsTable, dryRun);

        // Config: allow the user to add providers?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.AllowUserToAddProvider, this.Id, settingsTable, dryRun);

        // Config: allow the user to add LLM providers?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.AllowUserToAddLLMProvider, this.Id, settingsTable, dryRun);

        // Config: allow the user to add embedding providers?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.AllowUserToAddEmbeddingProvider, this.Id, settingsTable, dryRun);

        // Config: allow the user to add transcription providers?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.AllowUserToAddTranscriptionProvider, this.Id, settingsTable, dryRun);

        // Config: allow the user to add mailboxes?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.AllowUserToAddMailbox, this.Id, settingsTable, dryRun);

        // Config: allow the user to import configurations which others exported?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.AllowUserToImportConfigurationSnippets, this.Id, settingsTable, dryRun);

        // Config: allow the user to import profiles?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.AllowUserToImportProfile, this.Id, settingsTable, dryRun);

        // Config: allow the user to import LLM providers?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.AllowUserToImportLLMProvider, this.Id, settingsTable, dryRun);

        // Config: allow the user to import embedding providers?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.AllowUserToImportEmbeddingProvider, this.Id, settingsTable, dryRun);

        // Config: allow the user to import transcription providers?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.AllowUserToImportTranscriptionProvider, this.Id, settingsTable, dryRun);

        // Config: allow the user to import chat templates?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.AllowUserToImportChatTemplate, this.Id, settingsTable, dryRun);

        // Config: allow the user to import external data sources (ERI servers)?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.AllowUserToImportERIDataSource, this.Id, settingsTable, dryRun);

        // Config: allow the user to import document analysis policies?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.AllowUserToImportDocumentAnalysisPolicy, this.Id, settingsTable, dryRun);

        // Config: allow the user to import document templates?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.AllowUserToImportDocumentTemplate, this.Id, settingsTable, dryRun);

        // Config: allow the user to import plugin archives?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.AllowUserToImportPlugins, this.Id, settingsTable, dryRun);

        // Config: allow the user to import configuration plugin archives?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.AllowUserToImportConfigurationPlugins, this.Id, settingsTable, dryRun);

        // Config: allow the user to share or export plugins?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.AllowUserToSharePlugins, this.Id, settingsTable, dryRun);

        // Config: allow the user to back up the data of AI Studio?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.AllowUserToBackUpData, this.Id, settingsTable, dryRun);

        // Config: allow the user to restore the data of AI Studio from a backup?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.AllowUserToRestoreData, this.Id, settingsTable, dryRun);

        // Config: show administration settings?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.ShowAdminSettings, this.Id, settingsTable, dryRun);

        // Config: in which format do exports encrypt secrets?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.EnterpriseEncryptionExportFormat, this.Id, settingsTable, dryRun);

        // Config: add a disclosure to copied and exported AI-generated content?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.AddAIGeneratedContentDisclosure, this.Id, settingsTable, dryRun);
        
        // Config: preview features visibility
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.PreviewVisibility, this.Id, settingsTable, dryRun);
        
        // Config: enabled preview features (plugin contribution; users can enable additional features)
        ManagedConfiguration.TryProcessConfigurationWithPluginContribution(x => x.App, x => x.EnabledPreviewFeatures, this.Id, settingsTable, dryRun);
        
        // Config: hide some assistants?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.HiddenAssistants, this.Id, settingsTable, dryRun);

        // Config: disable some categories of assistants, built-in ones and plugins alike?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.DisabledAssistantCategories, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.DisabledCustomAssistantCategories, this.Id, settingsTable, dryRun);

        // Config: what happens to the assistants of categories users collapsed or hid?
        ManagedConfiguration.TryProcessConfiguration(x => x.AssistantsPage, x => x.CollapsedCategoryAssistants, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.AssistantsPage, x => x.HiddenCategoryAssistants, this.Id, settingsTable, dryRun);

        // Config: do assistants keep the inputs of users when they leave them?
        ManagedConfiguration.TryProcessConfiguration(x => x.AssistantsPage, x => x.InputsWhenLeaving, this.Id, settingsTable, dryRun);

        // Config: prohibit some providers?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.ProhibitedProviders, this.Id, settingsTable, dryRun);
        
        // Config: global voice recording shortcut
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.ShortcutVoiceRecording, this.Id, settingsTable, dryRun);

        // Config: global tool availability
        ManagedConfiguration.TryProcessConfiguration(x => x.Tools, x => x.EnableTools, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Tools, x => x.DisabledToolIds, this.Id, settingsTable, dryRun);

        // Config: which tool calls the user confirms before they run
        ManagedConfiguration.TryProcessConfiguration(x => x.Tools, x => x.ToolApprovalMode, this.Id, settingsTable, dryRun);

        // Config: may the user allow a tool which needs confirmation for a whole chat?
        ManagedConfiguration.TryProcessConfiguration(x => x.Tools, x => x.AllowApprovingToolsForWholeChat, this.Id, settingsTable, dryRun);

        // Config: does the AI search its tools when there are too many for its context window?
        ManagedConfiguration.TryProcessConfiguration(x => x.Tools, x => x.UseToolSearch, this.Id, settingsTable, dryRun);

        // Config: which tool collections require confirmation; the user decides the collections it leaves out
        ManagedConfiguration.TryProcessConfiguration(x => x.Tools, x => x.ToolApprovalByToolId, this.Id, settingsTable, dryRun);

        // Config: minimum provider confidence per tool collection; a tool outside of one forms its own
        ManagedConfiguration.TryProcessConfiguration(x => x.Tools, x => x.MinimumProviderConfidenceByToolId, this.Id, settingsTable, dryRun);
        if (!dryRun)
        {
            foreach (var collectionId in GetCollectionIdsWithoutOwnMinimumProviderConfidence(settingsTable))
                LOG.LogWarning("The configuration plugin '{PluginName}' sets a minimum provider confidence for '{CollectionId}', which always takes over that of '{OtherCollectionId}'. Ignoring it.", this.Name, collectionId, ToolSelectionRules.COLLECTIONS_PROTECTED_ALONG[collectionId]);
        }

        //
        // Config: settings of the individual tools, keyed by tool and field. Two tables rather
        // than a property per setting, so that tools an administrator's AI Studio does not know
        // at compile time — the ones plugin authors define — can be configured just the same.
        //
        ManagedConfiguration.TryProcessConfiguration(x => x.Tools, x => x.LockedToolSettings, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Tools, x => x.DefaultToolSettings, this.Id, settingsTable, dryRun);

        // Config: timeout for external HTTP requests
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.HttpClientTimeoutSeconds, this.Id, settingsTable, dryRun);

        // Config: share the feature usage with the operators of self-hosted servers?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.ShareFeatureUsageWithSelfHostedServerOperators, this.Id, settingsTable, dryRun);

        // Config: custom root certificates for external HTTP requests
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.ExternalHttpCustomRootCertificatesEnabled, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.ExternalHttpCustomRootCertificateBundlePath, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.ExternalHttpCustomRootCertificateAllowedHosts, this.Id, settingsTable, dryRun);

        // Config: provider confidence settings
        ManagedConfiguration.TryProcessConfiguration(x => x.Confidence, x => x.EnforceGlobalMinimumConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Confidence, x => x.GlobalMinimumConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Confidence, x => x.ShowProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Confidence, x => x.ConfidenceScheme, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Confidence, x => x.CustomConfidenceScheme, this.Id, settingsTable, dryRun);

        // Config: data source security settings
        ManagedConfiguration.TryProcessConfiguration(x => x.DataSourceSecurity, x => x.TrustedProviderIds, this.Id, settingsTable, dryRun);

        // Config: the least strict outbound data restriction a data source may have
        ManagedConfiguration.TryProcessConfiguration(x => x.DataSourceSecurity, x => x.MinimumOutboundDataRestriction, this.Id, settingsTable, dryRun);

        // Config: the least strict outbound data restriction a mailbox may have
        ManagedConfiguration.TryProcessConfiguration(x => x.MailboxSettings, x => x.MinimumOutboundDataRestriction, this.Id, settingsTable, dryRun);

        // Config: mailboxes only on the mail servers of the organization?
        ManagedConfiguration.TryProcessConfiguration(x => x.MailboxSettings, x => x.AllowOnlyOrganizationMailServers, this.Id, settingsTable, dryRun);

        // Config: the random pause between two indexing steps of local data sources
        var minimumPauseIsValid = ManagedConfiguration.TryProcessConfiguration(x => x.App.DataSourceIndexing, x => x.MinimumPauseBetweenStepsSeconds, this.Id, settingsTable, dryRun, validator: DataDataSourceIndexing.PAUSE_LIMITS.Allows);
        if (!minimumPauseIsValid && settingsTable.TryGetValue("DataDataSourceIndexing.MinimumPauseBetweenStepsSeconds", out _))
            LOG.LogWarning("The lower bound of the pause between indexing steps configured by plugin {ConfigPluginId} must be between {ShortestPauseSeconds} and {LongestPauseSeconds} seconds.", this.Id, DataDataSourceIndexing.PAUSE_LIMITS.ShortestSeconds, DataDataSourceIndexing.PAUSE_LIMITS.LongestSeconds);

        var maximumPauseIsValid = ManagedConfiguration.TryProcessConfiguration(x => x.App.DataSourceIndexing, x => x.MaximumPauseBetweenStepsSeconds, this.Id, settingsTable, dryRun, validator: DataDataSourceIndexing.PAUSE_LIMITS.Allows);
        if (!maximumPauseIsValid && settingsTable.TryGetValue("DataDataSourceIndexing.MaximumPauseBetweenStepsSeconds", out _))
            LOG.LogWarning("The upper bound of the pause between indexing steps configured by plugin {ConfigPluginId} must be between {ShortestPauseSeconds} and {LongestPauseSeconds} seconds.", this.Id, DataDataSourceIndexing.PAUSE_LIMITS.ShortestSeconds, DataDataSourceIndexing.PAUSE_LIMITS.LongestSeconds);

        if (minimumPauseIsValid && maximumPauseIsValid
            && settingsTable.TryGetValue("DataDataSourceIndexing.MinimumPauseBetweenStepsSeconds", out var minimumPauseValue) && minimumPauseValue.TryRead<int>(out var minimumPauseSeconds)
            && settingsTable.TryGetValue("DataDataSourceIndexing.MaximumPauseBetweenStepsSeconds", out var maximumPauseValue) && maximumPauseValue.TryRead<int>(out var maximumPauseSeconds)
            && maximumPauseSeconds < minimumPauseSeconds)
            LOG.LogWarning("The upper bound of the pause between indexing steps configured by plugin {ConfigPluginId} is below its lower bound. The lower bound of {MinimumPauseSeconds} seconds wins.", this.Id, minimumPauseSeconds);

        // Config: text content cleaner settings
        ManagedConfiguration.TryProcessConfiguration(x => x.TextContentCleaner, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.TextContentCleaner, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.TextContentCleaner, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);

        // Config: data source selection settings
        ManagedConfiguration.TryProcessConfiguration(x => x.DataSourceSelection, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.DataSourceSelection, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.DataSourceSelection, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);

        // Config: retrieval context validation settings
        ManagedConfiguration.TryProcessConfiguration(x => x.RetrievalContextValidation, x => x.EnableRetrievalContextValidation, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.RetrievalContextValidation, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.RetrievalContextValidation, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.RetrievalContextValidation, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.RetrievalContextValidation, x => x.NumParallelValidations, this.Id, settingsTable, dryRun);

        // Config: assistant plugin audit settings
        ManagedConfiguration.TryProcessConfiguration(x => x.AssistantPluginAudit, x => x.RequireAuditBeforeActivation, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.AssistantPluginAudit, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.AssistantPluginAudit, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.AssistantPluginAudit, x => x.MinimumLevel, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.AssistantPluginAudit, x => x.BlockActivationBelowMinimum, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.AssistantPluginAudit, x => x.AutomaticallyAuditAssistants, this.Id, settingsTable, dryRun);

        // Config: chat compression settings
        ManagedConfiguration.TryProcessConfiguration(x => x.ChatCompression, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.ChatCompression, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.ChatCompression, x => x.PreselectedFocus, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.ChatCompression, x => x.ContextWindowFullBehavior, this.Id, settingsTable, dryRun);

        var thresholdIsValid = ManagedConfiguration.TryProcessConfiguration(x => x.ChatCompression, x => x.ContextWindowThresholdPercent, this.Id, settingsTable, dryRun, validator: DataChatCompression.IsValidContextWindowThresholdPercent);
        if (!thresholdIsValid && settingsTable.TryGetValue("DataChatCompression.ContextWindowThresholdPercent", out _))
            LOG.LogWarning("The share of the context window configured by plugin {ConfigPluginId} for chat compression must be between {MinimumPercent} and {MaximumPercent} percent.", this.Id, DataChatCompression.MIN_CONTEXT_WINDOW_THRESHOLD_PERCENT, DataChatCompression.MAX_CONTEXT_WINDOW_THRESHOLD_PERCENT);

        var maxSummaryTokensIsValid = ManagedConfiguration.TryProcessConfiguration(x => x.ChatCompression, x => x.MaxSummaryTokens, this.Id, settingsTable, dryRun, validator: DataChatCompression.IsValidMaxSummaryTokens);
        if (!maxSummaryTokensIsValid && settingsTable.TryGetValue("DataChatCompression.MaxSummaryTokens", out _))
            LOG.LogWarning("The most tokens of a summary configured by plugin {ConfigPluginId} for chat compression must be between {MinimumTokens} and {MaximumTokens}.", this.Id, DataChatCompression.MIN_SUMMARY_TOKENS, DataChatCompression.MAX_SUMMARY_TOKENS);

        // Config: the analysis of document templates
        ManagedConfiguration.TryProcessConfiguration(x => x.DocumentStructureAnalysis, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.DocumentStructureAnalysis, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);

        // Config: filling document templates
        ManagedConfiguration.TryProcessConfiguration(x => x.DocumentTemplateFilling, x => x.IsEnabled, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.DocumentTemplateFilling, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.DocumentTemplateFilling, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.DocumentTemplateFilling, x => x.UnfilledFields, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.DocumentTemplateFilling, x => x.AdaptContent, this.Id, settingsTable, dryRun);

        // Config: describing images
        ManagedConfiguration.TryProcessConfiguration(x => x.ImageDescription, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.ImageDescription, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);

        // Config: checking mails for warning signs
        ManagedConfiguration.TryProcessConfiguration(x => x.MailTrust, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.MailTrust, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);

        // Config: the agent team
        this.ProcessAgentModeSettings(settingsTable, dryRun);

        // Config: enterprise-managed approvals for assistant plugins
        this.TryProcessEnterpriseApprovedAssistantPlugins(settingsTable, dryRun);
        
        // Handle configured objects such as LLM providers, chat templates, or data sources:
        foreach (var descriptor in PluginConfigurationObjectDescriptors.ALL)
            descriptor.TryParse(mainTable, this.Id, this.configObjects, dryRun, this.PluginPath);

        // Handle configured mandatory infos:
        this.TryReadMandatoryInfos(mainTable);

        // Handle configured introductions:
        this.TryReadIntroductions(mainTable);

        // Handle configured mail servers:
        this.TryReadMailboxProviders(mainTable);

        // Handle the configured prompt for the API key of the user:
        this.TryReadUserAPIKeyPrompt(mainTable);
        
        // Config: preselected provider?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);

        // Config: preselected profile?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.PreselectedProfile, Guid.Empty, this.Id, settingsTable, dryRun);

        // Config: preselected chat options?
        ManagedConfiguration.TryProcessConfiguration(x => x.Chat, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Chat, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Chat, x => x.PreselectedProfile, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Chat, x => x.PreselectedChatTemplate, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Chat, x => x.PreselectedDataSourcesDisabled, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Chat, x => x.PreselectedDataSourcesAutomaticSelection, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Chat, x => x.PreselectedDataSourcesAutomaticValidation, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Chat, x => x.PreselectedDataSourceIds, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Chat, x => x.PreselectedDataSourcesRetrievalMode, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Chat, x => x.SendToChatDataSourceBehavior, this.Id, settingsTable, dryRun);

        // Config: read changed attachments of a chat again?
        ManagedConfiguration.TryProcessConfiguration(x => x.Chat, x => x.ReadChangedAttachmentsAgain, this.Id, settingsTable, dryRun);

        // Config: what the chat page shows when the user returns to it?
        ManagedConfiguration.TryProcessConfiguration(x => x.Chat, x => x.ReturnBehavior, this.Id, settingsTable, dryRun);

        // Config: Slide Assistant template and defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.SlideBuilder, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessEditableDefaultId(x => x.SlideBuilder, x => x.PreselectedDocumentTemplate, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SlideBuilder, x => x.PreselectedFooterText, this.Id, settingsTable, dryRun);

        var maxBulletPointsIsValid = ManagedConfiguration.TryProcessConfiguration(x => x.SlideBuilder, x => x.PreselectedMaxBulletPointsPerSlide, this.Id, settingsTable, dryRun, validator: DataSlideBuilder.IsValidMaxBulletPointsPerSlide);
        if (!maxBulletPointsIsValid && settingsTable.TryGetValue("DataSlideBuilder.PreselectedMaxBulletPointsPerSlide", out _))
            LOG.LogWarning("The maximum number of bullet points per slide configured by plugin {ConfigPluginId} must be between 0 and {MaxBulletPoints}.", this.Id, DataSlideBuilder.MAX_BULLET_POINTS_PER_SLIDE);

        ManagedConfiguration.TryProcessConfiguration(x => x.SlideBuilder, x => x.PreselectedKeepEmptyPicturePlaceholders, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SlideBuilder, x => x.PreselectedPictureLibraryPath, this.Id, settingsTable, dryRun, convert: this.ResolvePluginDirectory);
        ManagedConfiguration.TryProcessConfiguration(x => x.SlideBuilder, x => x.PreselectedLayouts, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SlideBuilder, x => x.PreselectedTemplateSlideUses, this.Id, settingsTable, dryRun);

        // Config: Batch Processing Assistant defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.InputDirectory, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.OutputDirectory, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.FilePatterns, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.IncludeSubdirectories, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.IncludeHiddenFilesAndFolders, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.ExcludePatterns, this.Id, settingsTable, dryRun);

        var maxFileSizeIsValid = ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.MaxFileSizeMegabytes, this.Id, settingsTable, dryRun, validator: value => value >= FolderFileSelection.SMALLEST_MAX_FILE_SIZE_MEGABYTES);
        if (!maxFileSizeIsValid && settingsTable.TryGetValue("DataBatchProcessing.MaxFileSizeMegabytes", out _))
            LOG.LogWarning("The Batch Processing size limit configured by plugin {ConfigPluginId} must be at least {SmallestMaxFileSizeMegabytes} MB.", this.Id, FolderFileSelection.SMALLEST_MAX_FILE_SIZE_MEGABYTES);

        ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.PromptSource, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.FreePrompt, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.PromptFilePath, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.PreselectedPolicyId, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.OutputMode, this.Id, settingsTable, dryRun);

        var resultFileFormatIsValid = ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.ResultFileFormat, this.Id, settingsTable, dryRun, validator: DataBatchProcessing.IsValidResultFileFormat);
        if (!resultFileFormatIsValid && settingsTable.TryGetValue("DataBatchProcessing.ResultFileFormat", out _))
            LOG.LogWarning("The Batch Processing result file format configured by plugin {ConfigPluginId} must be one of {ResultFileFormats}.", this.Id, string.Join(", ", FileExportFormat.AnswerFormats));

        ManagedConfiguration.TryProcessEditableDefaultId(x => x.BatchProcessing, x => x.ResultDocumentTemplate, this.Id, settingsTable, dryRun);

        ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.CsvFileName, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.ResultColumnHeader, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.CsvSeparator, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.CustomCsvSeparator, this.Id, settingsTable, dryRun);
        
        // Config: the random pause between two files of the Batch Processing Assistant
        var minimumDelayIsValid = ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.MinimumDelaySeconds, this.Id, settingsTable, dryRun, validator: DataBatchProcessing.PAUSE_LIMITS.Allows);
        if (!minimumDelayIsValid && settingsTable.TryGetValue("DataBatchProcessing.MinimumDelaySeconds", out _))
            LOG.LogWarning("The Batch Processing minimum delay configured by plugin {ConfigPluginId} must be between {MinimumDelaySeconds} and {MaximumDelaySeconds} seconds.", this.Id, DataBatchProcessing.PAUSE_LIMITS.ShortestSeconds, DataBatchProcessing.PAUSE_LIMITS.LongestSeconds);

        var maximumDelayIsValid = ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.MaximumDelaySeconds, this.Id, settingsTable, dryRun, validator: DataBatchProcessing.PAUSE_LIMITS.Allows);
        if (!maximumDelayIsValid && settingsTable.TryGetValue("DataBatchProcessing.MaximumDelaySeconds", out _))
            LOG.LogWarning("The Batch Processing maximum delay configured by plugin {ConfigPluginId} must be between {MinimumDelaySeconds} and {MaximumDelaySeconds} seconds.", this.Id, DataBatchProcessing.PAUSE_LIMITS.ShortestSeconds, DataBatchProcessing.PAUSE_LIMITS.LongestSeconds);

        if (minimumDelayIsValid && maximumDelayIsValid
            && settingsTable.TryGetValue("DataBatchProcessing.MinimumDelaySeconds", out var minimumDelayValue) && minimumDelayValue.TryRead<int>(out var minimumDelaySeconds)
            && settingsTable.TryGetValue("DataBatchProcessing.MaximumDelaySeconds", out var maximumDelayValue) && maximumDelayValue.TryRead<int>(out var maximumDelaySeconds)
            && maximumDelaySeconds < minimumDelaySeconds)
            LOG.LogWarning("The Batch Processing maximum delay configured by plugin {ConfigPluginId} is below its minimum delay. The minimum delay of {MinimumDelaySeconds} seconds wins.", this.Id, minimumDelaySeconds);

        ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);

        // Config: Visual Briefing Assistant defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.VisualBriefing, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.VisualBriefing, x => x.PreselectedProfile, Guid.Empty, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.VisualBriefing, x => x.PreselectedTargetLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.VisualBriefing, x => x.PreselectedOtherLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.VisualBriefing, x => x.PreselectedAudienceProfile, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.VisualBriefing, x => x.PreselectedAudienceAgeGroup, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.VisualBriefing, x => x.PreselectedAudienceOrganizationalLevel, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.VisualBriefing, x => x.PreselectedAudienceExpertise, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.VisualBriefing, x => x.ShowSourceReferences, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.VisualBriefing, x => x.OptimizeImages, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.VisualBriefing, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);

        // Config: BeyondFacts Lab defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.BeyondFactsLab, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BeyondFactsLab, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BeyondFactsLab, x => x.AllowPromptOverrides, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BeyondFactsLab, x => x.OrganizationRules, this.Id, settingsTable, dryRun, convert: text => this.CheckBeyondFactsLabRules(text, dryRun));

        // Config: Model Comparison defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.ModelComparison, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.ModelComparison, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.ModelComparison, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.ModelComparison, x => x.PreselectedJudgeProvider, Guid.Empty, this.Id, settingsTable, dryRun);

        // Config: Assistant Builder defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.AssistantBuilder, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.AssistantBuilder, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.AssistantBuilder, x => x.PreselectedOutputLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.AssistantBuilder, x => x.PreselectedOtherOutputLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.AssistantBuilder, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);

        // Config: Prompt Optimizer defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.PromptOptimizer, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.PromptOptimizer, x => x.PreselectedTargetLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.PromptOptimizer, x => x.PreselectedOtherLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.PromptOptimizer, x => x.PreselectedImportantAspects, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.PromptOptimizer, x => x.PreselectedCustomPromptGuidePath, this.Id, settingsTable, dryRun, convert: this.ResolvePluginFile);
        ManagedConfiguration.TryProcessConfiguration(x => x.PromptOptimizer, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.PromptOptimizer, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);

        // Config: Translation assistant defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.Translation, x => x.DebounceIntervalMilliseconds, this.Id, settingsTable, dryRun, validator: DataTranslation.IsValidDebounceIntervalMilliseconds);
        ManagedConfiguration.TryProcessConfiguration(x => x.Translation, x => x.StartMode, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Translation, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Translation, x => x.PreselectLiveTranslation, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Translation, x => x.HideWebContentReader, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Translation, x => x.PreselectWebContentReader, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Translation, x => x.PreselectContentCleaner, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Translation, x => x.PreselectedTargetLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Translation, x => x.PreselectOtherLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Translation, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Translation, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);

        // Config: Text Summarizer assistant defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.TextSummarizer, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.TextSummarizer, x => x.HideWebContentReader, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.TextSummarizer, x => x.PreselectWebContentReader, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.TextSummarizer, x => x.PreselectContentCleaner, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.TextSummarizer, x => x.PreselectedTargetLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.TextSummarizer, x => x.PreselectedOtherLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.TextSummarizer, x => x.PreselectedComplexity, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.TextSummarizer, x => x.PreselectedExpertInField, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.TextSummarizer, x => x.PreselectedImportantAspects, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.TextSummarizer, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.TextSummarizer, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);

        // Config: Grammar & Spelling assistant defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.GrammarSpelling, x => x.StartMode, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.GrammarSpelling, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.GrammarSpelling, x => x.PreselectedTargetLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.GrammarSpelling, x => x.PreselectedOtherLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.GrammarSpelling, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.GrammarSpelling, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);

        // Config: Rewrite & Improve assistant defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.RewriteImprove, x => x.StartMode, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.RewriteImprove, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.RewriteImprove, x => x.PreselectedTargetLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.RewriteImprove, x => x.PreselectedOtherLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.RewriteImprove, x => x.PreselectedWritingStyle, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.RewriteImprove, x => x.PreselectedSentenceStructure, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.RewriteImprove, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.RewriteImprove, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);

        // Config: Synonyms assistant defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.Synonyms, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Synonyms, x => x.PreselectedLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Synonyms, x => x.PreselectedOtherLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Synonyms, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Synonyms, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);

        // Config: Agenda assistant defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.PreselectName, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.PreselectTopic, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.PreselectObjective, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.PreselectModerator, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.PreselectDuration, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.PreselectStartTime, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.PreselectIntroduceParticipants, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.PreselectNumberParticipants, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.PreselectActiveParticipation, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.PreselectIsMeetingVirtual, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.PreselectLocation, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.PreselectJointDinner, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.PreselectSocialActivity, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.PreselectArriveAndDepart, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.PreselectLunchTime, this.Id, settingsTable, dryRun, validator: DataAgenda.IsValidLunchTime);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.PreselectBreakTime, this.Id, settingsTable, dryRun, validator: DataAgenda.IsValidBreakTime);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.PreselectedTargetLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.PreselectedOtherLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.PreselectedProfile, this.Id, settingsTable, dryRun);

        // Config: E-Mail assistant defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.EMail, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.EMail, x => x.PreselectedTargetLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.EMail, x => x.PreselectOtherLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.EMail, x => x.PreselectedWritingStyle, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.EMail, x => x.Greeting, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.EMail, x => x.SenderName, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.EMail, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.EMail, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.EMail, x => x.PreselectedProfile, this.Id, settingsTable, dryRun);

        // Config: Legal Check assistant defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.LegalCheck, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.LegalCheck, x => x.HideWebContentReader, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.LegalCheck, x => x.PreselectWebContentReader, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.LegalCheck, x => x.PreselectContentCleaner, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.LegalCheck, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.LegalCheck, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.LegalCheck, x => x.PreselectedProfile, this.Id, settingsTable, dryRun);

        // Config: Job Posting assistant defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.JobPostings, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.JobPostings, x => x.PreselectedMandatoryInformation, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.JobPostings, x => x.PreselectedJobDescription, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.JobPostings, x => x.PreselectedQualifications, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.JobPostings, x => x.PreselectedResponsibilities, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.JobPostings, x => x.PreselectedCompanyName, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.JobPostings, x => x.PreselectedWorkLocation, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.JobPostings, x => x.PreselectedCountryLegalFramework, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.JobPostings, x => x.PreselectedTargetLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.JobPostings, x => x.PreselectOtherLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.JobPostings, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.JobPostings, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);

        // Config: SWOT Analysis assistant defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.SWOTAnalysis, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SWOTAnalysis, x => x.HideWebContentReader, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SWOTAnalysis, x => x.PreselectWebContentReader, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SWOTAnalysis, x => x.PreselectContentCleaner, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SWOTAnalysis, x => x.PreselectedTargetLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SWOTAnalysis, x => x.PreselectedOtherLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SWOTAnalysis, x => x.PreselectedImportantAspects, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SWOTAnalysis, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SWOTAnalysis, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);

        // Config: My Tasks assistant defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.MyTasks, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.MyTasks, x => x.PreselectedTargetLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.MyTasks, x => x.PreselectOtherLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.MyTasks, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.MyTasks, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.MyTasks, x => x.PreselectedProfile, this.Id, settingsTable, dryRun);

        // Config: Icon Finder assistant defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.IconFinder, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.IconFinder, x => x.PreselectedSource, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.IconFinder, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.IconFinder, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);

        // Config: Coding assistant defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.Coding, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Coding, x => x.PreselectCompilerMessages, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Coding, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Coding, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Coding, x => x.PreselectedProfile, this.Id, settingsTable, dryRun);

        // Config: ERI Server assistant defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.ERI, x => x.AutoSaveChanges, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.ERI, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.ERI, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.ERI, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.ERI, x => x.PreselectedProfile, this.Id, settingsTable, dryRun);

        // Config: Bias of the Day assistant defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.BiasOfTheDay, x => x.RestrictOneBiasPerDay, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BiasOfTheDay, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BiasOfTheDay, x => x.PreselectedTargetLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BiasOfTheDay, x => x.PreselectedOtherLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BiasOfTheDay, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BiasOfTheDay, x => x.PreselectedProfile, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BiasOfTheDay, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);

        // Config: Localization assistant defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.I18N, x => x.PreselectOptions, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.I18N, x => x.PreselectedLanguagePluginId, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.I18N, x => x.PreselectedTargetLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.I18N, x => x.PreselectOtherLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.I18N, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);

        // Config: Slide assistant defaults?
        ManagedConfiguration.TryProcessConfiguration(x => x.SlideBuilder, x => x.PreselectedProfile, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SlideBuilder, x => x.PreselectedProvider, Guid.Empty, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SlideBuilder, x => x.PreselectedTargetLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SlideBuilder, x => x.PreselectedOtherLanguage, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SlideBuilder, x => x.PreselectedAudienceProfile, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SlideBuilder, x => x.PreselectedAudienceAgeGroup, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SlideBuilder, x => x.PreselectedAudienceOrganizationalLevel, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SlideBuilder, x => x.PreselectedAudienceExpertise, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SlideBuilder, x => x.PreselectedOccasion, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SlideBuilder, x => x.PreselectedOtherOccasion, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SlideBuilder, x => x.PreselectedImportantAspects, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SlideBuilder, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);

        // Config: the tool selection of each assistant, and its preselected tools?
        // Chat, Coding, and Slide Builder always show their tools, and Batch Processing chooses them in a field of its own, so they have no visibility:
        ManagedConfiguration.TryProcessConfiguration(x => x.Chat, x => x.PreselectedToolIds, this.Id, settingsTable, dryRun, allowEditableDefault: true);
        ManagedConfiguration.TryProcessConfiguration(x => x.Coding, x => x.PreselectedToolIds, this.Id, settingsTable, dryRun, allowEditableDefault: true);
        ManagedConfiguration.TryProcessConfiguration(x => x.SlideBuilder, x => x.PreselectedToolIds, this.Id, settingsTable, dryRun, allowEditableDefault: true);
        ManagedConfiguration.TryProcessConfiguration(x => x.BatchProcessing, x => x.PreselectedToolIds, this.Id, settingsTable, dryRun, allowEditableDefault: true);
        ManagedConfiguration.TryProcessConfiguration(x => x.AssistantBuilder, x => x.ShowToolSelection, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.AssistantBuilder, x => x.PreselectedToolIds, this.Id, settingsTable, dryRun, allowEditableDefault: true);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.ShowToolSelection, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Agenda, x => x.PreselectedToolIds, this.Id, settingsTable, dryRun, allowEditableDefault: true);
        ManagedConfiguration.TryProcessConfiguration(x => x.BiasOfTheDay, x => x.ShowToolSelection, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.BiasOfTheDay, x => x.PreselectedToolIds, this.Id, settingsTable, dryRun, allowEditableDefault: true);
        ManagedConfiguration.TryProcessConfiguration(x => x.EMail, x => x.ShowToolSelection, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.EMail, x => x.PreselectedToolIds, this.Id, settingsTable, dryRun, allowEditableDefault: true);
        ManagedConfiguration.TryProcessConfiguration(x => x.GrammarSpelling, x => x.ShowToolSelection, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.GrammarSpelling, x => x.PreselectedToolIds, this.Id, settingsTable, dryRun, allowEditableDefault: true);
        ManagedConfiguration.TryProcessConfiguration(x => x.I18N, x => x.ShowToolSelection, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.I18N, x => x.PreselectedToolIds, this.Id, settingsTable, dryRun, allowEditableDefault: true);
        ManagedConfiguration.TryProcessConfiguration(x => x.IconFinder, x => x.ShowToolSelection, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.IconFinder, x => x.PreselectedToolIds, this.Id, settingsTable, dryRun, allowEditableDefault: true);
        ManagedConfiguration.TryProcessConfiguration(x => x.JobPostings, x => x.ShowToolSelection, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.JobPostings, x => x.PreselectedToolIds, this.Id, settingsTable, dryRun, allowEditableDefault: true);
        ManagedConfiguration.TryProcessConfiguration(x => x.LegalCheck, x => x.ShowToolSelection, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.LegalCheck, x => x.PreselectedToolIds, this.Id, settingsTable, dryRun, allowEditableDefault: true);
        ManagedConfiguration.TryProcessConfiguration(x => x.MyTasks, x => x.ShowToolSelection, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.MyTasks, x => x.PreselectedToolIds, this.Id, settingsTable, dryRun, allowEditableDefault: true);
        ManagedConfiguration.TryProcessConfiguration(x => x.RewriteImprove, x => x.ShowToolSelection, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.RewriteImprove, x => x.PreselectedToolIds, this.Id, settingsTable, dryRun, allowEditableDefault: true);
        ManagedConfiguration.TryProcessConfiguration(x => x.SWOTAnalysis, x => x.ShowToolSelection, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.SWOTAnalysis, x => x.PreselectedToolIds, this.Id, settingsTable, dryRun, allowEditableDefault: true);
        ManagedConfiguration.TryProcessConfiguration(x => x.Synonyms, x => x.ShowToolSelection, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Synonyms, x => x.PreselectedToolIds, this.Id, settingsTable, dryRun, allowEditableDefault: true);
        ManagedConfiguration.TryProcessConfiguration(x => x.TextSummarizer, x => x.ShowToolSelection, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.TextSummarizer, x => x.PreselectedToolIds, this.Id, settingsTable, dryRun, allowEditableDefault: true);
        ManagedConfiguration.TryProcessConfiguration(x => x.Translation, x => x.ShowToolSelection, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.Translation, x => x.PreselectedToolIds, this.Id, settingsTable, dryRun, allowEditableDefault: true);

        // Config: transcription provider?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.UseTranscriptionProvider, Guid.Empty, this.Id, settingsTable, dryRun);

        // Config: transcription Opus bitrate?
        ManagedConfiguration.TryProcessConfiguration(x => x.App, x => x.OpusBitrate, this.Id, settingsTable, dryRun);

        message = string.Empty;
        return true;
    }

    /// <summary>
    /// Resolves a file this plugin names in a setting: a relative path against the plugin directory,
    /// so the plugin can ship the file itself.
    /// </summary>
    /// <returns>The full path, or null when the file cannot be used, which leaves the setting untouched.</returns>
    private string? ResolvePluginFile(string path)
    {
        if (PluginFilePath.TryResolve(path, this.PluginPath, out var resolvedPath, out var issue))
            return resolvedPath;

        LOG.LogWarning($"The configuration plugin '{this.Name}' names the file '{path}', which cannot be used: {issue}");
        return null;
    }

    /// <summary>
    /// Resolves a folder this plugin names in a setting: a relative path against the plugin directory,
    /// so the plugin can ship the folder itself.
    /// </summary>
    /// <returns>The full path, or null when the folder cannot be used, which leaves the setting untouched.</returns>
    private string? ResolvePluginDirectory(string path)
    {
        if (PluginFilePath.TryResolveDirectory(path, this.PluginPath, out var resolvedPath, out var issue))
            return resolvedPath;

        LOG.LogWarning($"The configuration plugin '{this.Name}' names the folder '{path}', which cannot be used: {issue}");
        return null;
    }

    /// <summary>
    /// Checks the notes this plugin sets for public appearances in the BeyondFacts Lab: with LF line breaks, without
    /// spaces around them, and no longer than the lab takes.
    /// </summary>
    /// <param name="text">The notes as the plugin wrote them.</param>
    /// <param name="dryRun">Whether this is the dry run, which comes before the actual one and reports nothing.</param>
    /// <returns>The notes to store, or null when they are too long, which leaves the lab without notes of this plugin.</returns>
    private string? CheckBeyondFactsLabRules(string text, bool dryRun)
    {
        var rules = text.ReplaceLineEndings("\n").Trim();
        if (rules.Length <= DataBeyondFactsLab.ORGANIZATION_RULES_MAX_CHARACTERS)
            return rules;

        if (!dryRun)
            LOG.LogWarning("The configuration plugin '{PluginName}' sets notes of {Characters} characters for the BeyondFacts Lab, which takes at most {MaxCharacters}. Ignoring them.", this.Name, rules.Length, DataBeyondFactsLab.ORGANIZATION_RULES_MAX_CHARACTERS);

        return null;
    }

    /// <summary>
    /// Finds the collections for which a plugin sets a minimum provider confidence although it has no effect.
    /// </summary>
    /// <remarks>
    /// The organization may have meant a stricter level than the one which applies, so it has to learn about it, see
    /// ToolSelectionRules.COLLECTIONS_PROTECTED_ALONG.
    /// </remarks>
    /// <param name="settingsTable">The table of settings of the plugin.</param>
    /// <returns>The IDs of the collections, none for most plugins.</returns>
    internal static IReadOnlyList<string> GetCollectionIdsWithoutOwnMinimumProviderConfidence(LuaTable settingsTable)
    {
        if (!settingsTable.TryGetValue(MINIMUM_PROVIDER_CONFIDENCE_SETTING, out var configuredValue) || !configuredValue.TryRead<LuaTable>(out var configuredTable))
            return [];

        return ToolSelectionRules.COLLECTIONS_PROTECTED_ALONG.Keys.Where(collectionId => configuredTable.ContainsKey(collectionId)).ToList();
    }

    private static bool TryValidateMinimumProviderConfidenceConfiguration(LuaTable settingsTable, out string message)
    {
        message = string.Empty;
        if (!settingsTable.TryGetValue(MINIMUM_PROVIDER_CONFIDENCE_SETTING, out var configuredValue))
            return true;

        if (configuredValue.Type is not LuaValueType.Table || !configuredValue.TryRead<LuaTable>(out var configuredTable))
        {
            message = $"The setting '{MINIMUM_PROVIDER_CONFIDENCE_SETTING}' must be a table of tool or collection IDs and confidence levels.";
            return false;
        }

        var previousKey = LuaValue.Nil;
        while (configuredTable.TryGetNext(previousKey, out var pair))
        {
            previousKey = pair.Key;
            if (!pair.Key.TryRead<string>(out var toolId) || string.IsNullOrWhiteSpace(toolId) ||
                !pair.Value.TryRead<string>(out var configuredLevel) ||
                !Enum.TryParse<ConfidenceLevel>(configuredLevel, true, out var confidenceLevel) ||
                !Enum.IsDefined(confidenceLevel) ||
                confidenceLevel is ConfidenceLevel.UNKNOWN)
            {
                message = $"The setting '{MINIMUM_PROVIDER_CONFIDENCE_SETTING}' contains an invalid tool or collection ID or confidence level. Allowed confidence levels are NONE, UNTRUSTED, VERY_LOW, LOW, MODERATE, MEDIUM, and HIGH.";
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Checks the table of the tool collections which require confirmation, before anything of the plugin applies.
    /// </summary>
    /// <remarks>
    /// A plugin with a value which is no ToolApprovalNeed is refused as a whole, like one with an invalid minimum
    /// confidence: reading such a value as either need would decide on behalf of the organization, which wrote
    /// something else.
    /// </remarks>
    /// <param name="settingsTable">The table of settings of the plugin.</param>
    /// <param name="message">Why the plugin is refused, or empty.</param>
    /// <returns>True when the table is missing or valid.</returns>
    internal static bool TryValidateToolApprovalConfiguration(LuaTable settingsTable, out string message)
    {
        const string SETTING_NAME = "DataTools.ToolApprovalByToolId";
        message = string.Empty;
        if (!settingsTable.TryGetValue(SETTING_NAME, out var configuredValue))
            return true;

        if (configuredValue.Type is not LuaValueType.Table || !configuredValue.TryRead<LuaTable>(out var configuredTable))
        {
            message = $"The setting '{SETTING_NAME}' must be a table of tool or collection IDs and the values REQUIRED or NOT_REQUIRED.";
            return false;
        }

        var previousKey = LuaValue.Nil;
        while (configuredTable.TryGetNext(previousKey, out var pair))
        {
            previousKey = pair.Key;
            if (!pair.Key.TryRead<string>(out var toolId) || string.IsNullOrWhiteSpace(toolId) ||
                !pair.Value.TryRead<string>(out var configuredNeed) ||
                !ToolApprovalNeeds.TryParse(configuredNeed, out _))
            {
                message = $"The setting '{SETTING_NAME}' contains an invalid tool or collection ID or value. Allowed values are REQUIRED and NOT_REQUIRED.";
                return false;
            }
        }

        return true;
    }

    private void ProcessAgentModeSettings(LuaTable settingsTable, bool dryRun)
    {
        ManagedConfiguration.TryProcessConfiguration(x => x.AgentMode, x => x.DefaultHarnessId, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.AgentMode, x => x.MinimumProviderConfidence, this.Id, settingsTable, dryRun);

        // Entries which are no such thing never match a role, so they do no harm, but the organization has to hear about them:
        ManagedConfiguration.TryProcessConfiguration(x => x.AgentMode, x => x.ProviderByRole, this.Id, settingsTable, dryRun);
        if (!dryRun)
        {
            foreach (var key in GetInvalidAgentRoleProviders(settingsTable))
                LOG.LogWarning("The configuration plugin '{PluginName}' chooses a provider for '{RoleKey}' in {SettingName}, which is ignored: a key is the ID of an agent team, or the one of a team and the one of its role with a dot in between, and a value is the ID of a provider.", this.Name, key, AGENT_ROLE_PROVIDERS_SETTING);
        }

        // What the team may use for a task:
        ManagedConfiguration.TryProcessConfiguration(x => x.AgentMode, x => x.BudgetLevel, this.Id, settingsTable, dryRun);
        this.ProcessLimitedNumber(x => x.AgentMode, x => x.MaximumTokensPerSession, DataAgentMode.TOKEN_LIMITS, settingsTable, dryRun);
        this.ProcessLimitedNumber(x => x.AgentMode, x => x.MaximumActiveMinutesPerSession, DataAgentMode.ACTIVE_MINUTE_LIMITS, settingsTable, dryRun);
        this.ProcessLimitedNumber(x => x.AgentMode, x => x.MaximumSubAgentsPerSession, DataAgentMode.SUB_AGENT_LIMITS, settingsTable, dryRun);

        // What the team asks of a server which many people share:
        this.ProcessLimitedNumber(x => x.AgentMode, x => x.MaximumParallelRuns, DataAgentMode.PARALLEL_RUN_LIMITS, settingsTable, dryRun);
        this.ProcessLimitedNumber(x => x.AgentMode, x => x.MinimumPauseBetweenStepsSeconds, new(DataAgentMode.PAUSE_LIMITS.ShortestSeconds, DataAgentMode.PAUSE_LIMITS.LongestSeconds), settingsTable, dryRun);
        this.ProcessLimitedNumber(x => x.AgentMode, x => x.MaximumPauseBetweenStepsSeconds, new(DataAgentMode.PAUSE_LIMITS.ShortestSeconds, DataAgentMode.PAUSE_LIMITS.LongestSeconds), settingsTable, dryRun);
        this.ProcessLimitedNumber(x => x.AgentMode, x => x.MaximumProviderWaitMinutes, DataAgentMode.PROVIDER_WAIT_MINUTE_LIMITS, settingsTable, dryRun);

        ManagedConfiguration.TryProcessConfiguration(x => x.AgentMode, x => x.AllowAdditionalSearchRequests, this.Id, settingsTable, dryRun);
        ManagedConfiguration.TryProcessConfiguration(x => x.AgentMode, x => x.AlwaysShowMoreSettings, this.Id, settingsTable, dryRun);
    }

    /// <summary>
    /// Processes a number which has to lie within limits. One beyond them is ignored, and the log says so.
    /// </summary>
    private void ProcessLimitedNumber<TClass, TNumber>(Expression<Func<Data, TClass>> configSelection, Expression<Func<TClass, TNumber>> propertyExpression, NumberLimits<TNumber> limits, LuaTable settingsTable, bool dryRun) where TNumber : struct, INumber<TNumber>
    {
        var settingName = SettingsManager.ToSettingName(propertyExpression);
        if (!ManagedConfiguration.TryProcessConfiguration(configSelection, propertyExpression, this.Id, settingsTable, dryRun, validator: limits.Allows) && settingsTable.TryGetValue(settingName, out _))
            LOG.LogWarning("The setting {SettingName} configured by plugin {ConfigPluginId} is ignored, because it must be a number between {Minimum} and {Maximum}.", settingName, this.Id, limits.Minimum, limits.Maximum);
    }

    /// <summary>
    /// Finds the entries of DataAgentMode.ProviderByRole which can never apply, e.g., because of a typing error.
    /// </summary>
    /// <param name="settingsTable">The table of settings of the plugin.</param>
    /// <returns>The keys of these entries, none for most plugins.</returns>
    internal static IReadOnlyList<string> GetInvalidAgentRoleProviders(LuaTable settingsTable)
    {
        if (!settingsTable.TryGetValue(AGENT_ROLE_PROVIDERS_SETTING, out var configuredValue) || !configuredValue.TryRead<LuaTable>(out var configuredTable))
            return [];

        var invalidKeys = new List<string>();
        var previousKey = LuaValue.Nil;
        while (configuredTable.TryGetNext(previousKey, out var pair))
        {
            previousKey = pair.Key;
            var isValid = pair.Key.TryRead<string>(out var key) && AgentRoleProviders.IsValidKey(key) && pair.Value.TryRead<string>(out var providerId) && Guid.TryParse(providerId, out _);
            if (!isValid)
                invalidKeys.Add(pair.Key.ToString());
        }

        return invalidKeys;
    }

    private void TryProcessEnterpriseApprovedAssistantPlugins(LuaTable settingsTable, bool dryRun)
    {
        if (!ManagedConfiguration.TryGet(x => x.AssistantPluginAudit, x => x.EnterpriseApprovedPlugins, out ConfigMeta<DataAssistantPluginAudit, IList<DataAssistantPluginEnterpriseApproval>> configMeta))
            return;

        var settingName = SettingsManager.ToSettingName<DataAssistantPluginAudit, IList<DataAssistantPluginEnterpriseApproval>>(x => x.EnterpriseApprovedPlugins);
        var successful = false;
        IList<DataAssistantPluginEnterpriseApproval> configuredApprovals = [];

        if (settingsTable.TryGetValue(settingName, out var configuredLuaValue)
            && configuredLuaValue.Type is LuaValueType.Table
            && configuredLuaValue.TryRead<LuaTable>(out var approvalsTable))
        {
            var approvals = new List<DataAssistantPluginEnterpriseApproval>(approvalsTable.ArrayLength);
            for (var index = 1; index <= approvalsTable.ArrayLength; index++)
            {
                var entryValue = approvalsTable[index];
                if (entryValue.TryRead<string>(out var hashText))
                {
                    var normalizedHash = NormalizeApprovalHash(hashText);
                    if (!string.IsNullOrWhiteSpace(normalizedHash))
                        approvals.Add(new() { PluginHash = normalizedHash });
                    else
                        LOG.LogWarning("The enterprise assistant approval entry at index {Index} contains an empty hash (config plugin id: {ConfigPluginId}).", index, this.Id);

                    continue;
                }

                if (!entryValue.TryRead<LuaTable>(out var entryTable))
                {
                    LOG.LogWarning("The enterprise assistant approval entry at index {Index} is neither a string nor a table (config plugin id: {ConfigPluginId}).", index, this.Id);
                    continue;
                }

                if (!TryParseEnterpriseApprovedAssistantPlugin(index, entryTable, this.Id, out var approval))
                    continue;

                approvals.Add(approval);
            }

            // A configuration may list the same hash more than once, e.g. once to describe the
            // plugin and once to activate it. Combine those before anything else sees them:
            configuredApprovals = CombineApprovals(approvals);
            successful = true;
        }

        if (dryRun)
            return;

        //
        // Only a configuration which speaks for an organization may approve assistant plugins: one
        // deployed by a configuration server, or one staged in the test directory. An approval marks
        // a plugin as safe without any security audit, and the user interface states that the
        // organization approved it. No local configuration plugin may make that claim: it would
        // disable the security audit for arbitrary assistant plugins while telling the user that
        // their organization vouched for them.
        //
        // We decide by the plugin path. The self-declared DEPLOYED_USING_CONFIG_SERVER field would
        // not do, because any plugin can set it to true.
        //
        if (!PluginFactory.IsOrganizationConfigurationPath(this.PluginPath))
        {
            if (successful)
                LOG.LogWarning("The configuration plugin '{ConfigPluginId}' at '{PluginPath}' declares enterprise approvals for assistant plugins, but your organization's IT did not deploy it. Ignoring these approvals: only configuration plugins from a configuration server or from the test directory may approve assistant plugins.", this.Id, this.PluginPath);

            return;
        }

        if (PluginFactory.IsEnterpriseTestConfigurationPath(this.PluginPath))
            LOG.LogWarning("The test configuration plugin '{ConfigPluginId}' at '{PluginPath}' approves assistant plugins. These approvals are valid for this session only: AI Studio empties the test directory on every start.", this.Id, this.PluginPath);

        switch (successful)
        {
            case true:
                //
                // Approvals of several configuration plugins add up. An approval list is a pure
                // allowlist over hashes: not listing a plugin already means "not approved", so
                // replacing the list would only ever withdraw the approvals of another
                // configuration without expressing anything new.
                //
                configMeta.SetPluginContribution(configuredApprovals, this.Id);

                // Merge into the stored list right away, so the approvals of this plugin take
                // effect immediately. PluginFactory.LoadAll recomputes the authoritative list once
                // every configuration plugin has contributed:
                configMeta.SetValue(CombineApprovals(configMeta.GetValue().Concat(configuredApprovals)));
                configMeta.LockConfiguration(this.Id);
                break;

            case false when configMeta.IsLocked && configMeta.LockedByConfigPluginId == this.Id:
                configMeta.RemovePluginContribution(this.Id);
                configMeta.ResetLockedConfiguration();
                break;

            case false:
                configMeta.RemovePluginContribution(this.Id);
                break;
        }
    }

    /// <summary>
    /// Recomputes the effective enterprise approvals from the contributions of all configuration plugins.
    /// </summary>
    /// <remarks>
    /// Every configuration plugin merges its own approvals into the stored list while it starts, but
    /// nothing there can withdraw the approvals of a plugin which was removed in the meantime. This
    /// method rebuilds the list from the remaining contributions and is therefore called once all
    /// configuration plugins have been started.
    /// </remarks>
    /// <returns>True when the effective approvals changed, otherwise false.</returns>
    public static bool RefreshEnterpriseApprovedAssistantPlugins()
    {
        if (!ManagedConfiguration.TryGet(x => x.AssistantPluginAudit, x => x.EnterpriseApprovedPlugins, out ConfigMeta<DataAssistantPluginAudit, IList<DataAssistantPluginEnterpriseApproval>> configMeta))
            return false;

        var effectiveApprovals = CombineApprovals(configMeta.PluginContributions.Values.SelectMany(contribution => contribution));

        // Compare by what an approval decides, so a different order alone does not rewrite the
        // settings on every start, while a changed activation does reach the user:
        var currentApprovals = configMeta.GetValue();
        if (HaveApprovalsSameEffect(currentApprovals, effectiveApprovals))
            return false;

        LOG.LogInformation($"The enterprise approvals for assistant plugins changed from {currentApprovals.Count} to {effectiveApprovals.Count} entries, contributed by {configMeta.PluginContributions.Count} configuration plugin(s).");
        configMeta.SetValue(effectiveApprovals);
        return true;
    }

    /// <summary>
    /// Reduces approvals of several configuration plugins to one entry per assistant plugin hash.
    /// </summary>
    /// <remarks>
    /// Approving the same plugin twice is normal: a base configuration approves it for the whole
    /// organization, and a department configuration lists it again to activate it. Keeping only the
    /// entry seen first would silently drop what the other one asked for, and the contributions
    /// carry no guaranteed order, so which one that is could differ from start to start.
    /// </remarks>
    /// <param name="approvals">The approvals of all configuration plugins, in any order.</param>
    /// <returns>One approval per hash, in the order the hashes were first seen.</returns>
    private static List<DataAssistantPluginEnterpriseApproval> CombineApprovals(IEnumerable<DataAssistantPluginEnterpriseApproval> approvals)
    {
        var combined = new List<DataAssistantPluginEnterpriseApproval>();
        var positionByHash = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var approval in approvals)
        {
            if (positionByHash.TryGetValue(approval.PluginHash, out var position))
            {
                combined[position] = MergeApprovals(combined[position], approval);
                continue;
            }

            positionByHash[approval.PluginHash] = combined.Count;
            combined.Add(approval);
        }

        return combined;
    }

    /// <summary>
    /// Combines two approvals of the same assistant plugin hash into a single one.
    /// </summary>
    /// <remarks>
    /// The two activation fields are combined in opposite directions on purpose. One configuration
    /// asking for the activation is enough to activate, because not asking for it says nothing
    /// against it. The freedom to switch the assistant off again, however, only survives when every
    /// configuration which does ask for the activation grants it: otherwise a department could take
    /// back a lock the organization deliberately set. An approval which does not ask for the
    /// activation at all expresses nothing about that freedom and is therefore not counted.<br/><br/>
    /// The result of these two fields does not depend on the order the approvals arrive in. For the
    /// descriptive fields, the first value which says anything wins, and the approval date is the
    /// earliest one given: the plugin has been approved since then.
    /// </remarks>
    /// <param name="first">The approval seen first.</param>
    /// <param name="second">The approval to combine it with.</param>
    /// <returns>The combined approval.</returns>
    private static DataAssistantPluginEnterpriseApproval MergeApprovals(DataAssistantPluginEnterpriseApproval first, DataAssistantPluginEnterpriseApproval second) => new()
    {
        PluginHash = first.PluginHash,
        DisplayName = string.IsNullOrWhiteSpace(first.DisplayName) ? second.DisplayName : first.DisplayName,
        Comment = string.IsNullOrWhiteSpace(first.Comment) ? second.Comment : first.Comment,
        ApprovedBy = string.IsNullOrWhiteSpace(first.ApprovedBy) ? second.ApprovedBy : first.ApprovedBy,
        ApprovedAtUtc = EarliestApprovalTime(first.ApprovedAtUtc, second.ApprovedAtUtc),

        Activate = first.Activate || second.Activate,
        AllowUserOverride = (first.Activate, second.Activate) switch
        {
            (true, true) => first.AllowUserOverride && second.AllowUserOverride,
            (true, false) => first.AllowUserOverride,
            (false, true) => second.AllowUserOverride,
            _ => false,
        },
    };

    private static DateTimeOffset? EarliestApprovalTime(DateTimeOffset? first, DateTimeOffset? second) => (first, second) switch
    {
        (null, _) => second,
        (_, null) => first,
        _ => first <= second ? first : second,
    };

    /// <summary>
    /// Checks whether two approval lists decide the same thing for every assistant plugin.
    /// </summary>
    /// <remarks>
    /// This is what tells a rewrite of the settings apart from a mere reordering of the same
    /// approvals. Only the hash and the two activation fields are compared: the descriptive fields
    /// change nothing about what an approval does, and rewriting the settings because a comment was
    /// reworded would store the file on every start.
    /// </remarks>
    /// <param name="currentApprovals">The approvals currently stored in the settings.</param>
    /// <param name="effectiveApprovals">The approvals recomputed from the contributions.</param>
    /// <returns>True when both lists have the same effect, otherwise false.</returns>
    private static bool HaveApprovalsSameEffect(IList<DataAssistantPluginEnterpriseApproval> currentApprovals, IList<DataAssistantPluginEnterpriseApproval> effectiveApprovals)
    {
        if (currentApprovals.Count != effectiveApprovals.Count)
            return false;

        var currentByHash = new Dictionary<string, DataAssistantPluginEnterpriseApproval>(StringComparer.Ordinal);
        foreach (var approval in currentApprovals)
            currentByHash[approval.PluginHash] = approval;

        foreach (var effectiveApproval in effectiveApprovals)
        {
            if (!currentByHash.TryGetValue(effectiveApproval.PluginHash, out var currentApproval))
                return false;

            if (currentApproval.Activate != effectiveApproval.Activate || currentApproval.AllowUserOverride != effectiveApproval.AllowUserOverride)
                return false;
        }

        return true;
    }

    private static bool TryParseEnterpriseApprovedAssistantPlugin(int index, LuaTable table, Guid configPluginId, out DataAssistantPluginEnterpriseApproval approval)
    {
        approval = new();

        if (!table.TryGetValue("PluginHash", out var pluginHashValue) || !pluginHashValue.TryRead<string>(out var pluginHash))
        {
            LOG.LogWarning("The enterprise assistant approval entry at index {Index} is missing a valid PluginHash (config plugin id: {ConfigPluginId}).", index, configPluginId);
            return false;
        }

        var normalizedHash = NormalizeApprovalHash(pluginHash);
        if (string.IsNullOrWhiteSpace(normalizedHash))
        {
            LOG.LogWarning("The enterprise assistant approval entry at index {Index} contains an empty PluginHash (config plugin id: {ConfigPluginId}).", index, configPluginId);
            return false;
        }

        var displayName = TryReadOptionalString(table, "DisplayName");
        var comment = TryReadOptionalString(table, "Comment");
        var approvedBy = TryReadOptionalString(table, "ApprovedBy");
        var approvedAtUtc = TryReadOptionalDateTimeOffset(table, "ApprovedAtUtc", index, configPluginId);
        var activate = TryReadOptionalBool(table, "Activate", index, configPluginId);
        var allowUserOverride = TryReadOptionalBool(table, "AllowUserOverride", index, configPluginId);

        if (allowUserOverride && !activate)
            LOG.LogWarning("The enterprise assistant approval entry at index {Index} allows the user to override an activation it never asks for. 'AllowUserOverride' has no effect without 'Activate' (config plugin id: {ConfigPluginId}).", index, configPluginId);

        approval = new()
        {
            PluginHash = normalizedHash,
            DisplayName = displayName,
            Comment = comment,
            ApprovedBy = approvedBy,
            ApprovedAtUtc = approvedAtUtc,
            Activate = activate,
            AllowUserOverride = allowUserOverride,
        };
        return true;
    }

    private static string TryReadOptionalString(LuaTable table, string key)
    {
        return table.TryGetValue(key, out var value) && value.TryRead<string>(out var text)
            ? text
            : string.Empty;
    }

    private static bool TryReadOptionalBool(LuaTable table, string key, int index, Guid configPluginId)
    {
        if (!table.TryGetValue(key, out var value))
            return false;

        if (value.TryRead<bool>(out var flag))
            return flag;

        LOG.LogWarning("The enterprise assistant approval entry at index {Index} contains an invalid {Key} value. Expected a boolean (config plugin id: {ConfigPluginId}).", index, key, configPluginId);
        return false;
    }

    private static DateTimeOffset? TryReadOptionalDateTimeOffset(LuaTable table, string key, int index, Guid configPluginId)
    {
        if (!table.TryGetValue(key, out var value))
            return null;

        if (value.TryRead<string>(out var text) && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
            return parsed.ToUniversalTime();

        LOG.LogWarning("The enterprise assistant approval entry at index {Index} contains an invalid {Key} value (config plugin id: {ConfigPluginId}).", index, key, configPluginId);
        return null;
    }

    private static string NormalizeApprovalHash(string hash) => string.IsNullOrWhiteSpace(hash) ? string.Empty : hash.Trim().ToUpperInvariant();

    private void TryReadMandatoryInfos(LuaTable mainTable)
    {
        if (!mainTable.TryGetValue("MANDATORY_INFOS", out var mandatoryInfosValue) || !mandatoryInfosValue.TryRead<LuaTable>(out var mandatoryInfosTable))
            return;

        for (var i = 1; i <= mandatoryInfosTable.ArrayLength; i++)
        {
            var luaMandatoryInfoValue = mandatoryInfosTable[i];
            if (!luaMandatoryInfoValue.TryRead<LuaTable>(out var luaMandatoryInfoTable))
            {
                LOG.LogWarning("The table 'MANDATORY_INFOS' entry at index {Index} is not a valid table (config plugin id: {ConfigPluginId}).", i, this.Id);
                continue;
            }

            if (DataMandatoryInfo.TryParseConfiguration(i, luaMandatoryInfoTable, this.Id, out var mandatoryInfo))
                this.mandatoryInfos.Add(mandatoryInfo);
            else
                LOG.LogWarning("The table 'MANDATORY_INFOS' entry at index {Index} does not contain a valid mandatory info (config plugin id: {ConfigPluginId}).", i, this.Id);
        }
    }

    private void TryReadIntroductions(LuaTable mainTable)
    {
        if (!mainTable.TryGetValue("INTRODUCTIONS", out var introductionsValue) || !introductionsValue.TryRead<LuaTable>(out var introductionsTable))
            return;

        for (var i = 1; i <= introductionsTable.ArrayLength; i++)
        {
            var luaIntroductionValue = introductionsTable[i];
            if (!luaIntroductionValue.TryRead<LuaTable>(out var luaIntroductionTable))
            {
                LOG.LogWarning("The table 'INTRODUCTIONS' entry at index {Index} is not a valid table (config plugin id: {ConfigPluginId}).", i, this.Id);
                continue;
            }

            if (DataIntroduction.TryParseConfiguration(i, luaIntroductionTable, this.Id, out var introduction))
                this.introductions.Add(introduction);
            else
                LOG.LogWarning("The table 'INTRODUCTIONS' entry at index {Index} does not contain a valid introduction (config plugin id: {ConfigPluginId}).", i, this.Id);
        }
    }

    private void TryReadMailboxProviders(LuaTable mainTable)
    {
        if (!mainTable.TryGetValue("MAILBOX_PROVIDERS", out var mailboxProvidersValue) || !mailboxProvidersValue.TryRead<LuaTable>(out var mailboxProvidersTable))
            return;

        for (var i = 1; i <= mailboxProvidersTable.ArrayLength; i++)
        {
            var luaMailboxProviderValue = mailboxProvidersTable[i];
            if (!luaMailboxProviderValue.TryRead<LuaTable>(out var luaMailboxProviderTable))
            {
                LOG.LogWarning("The table 'MAILBOX_PROVIDERS' entry at index {Index} is not a valid table (config plugin id: {ConfigPluginId}).", i, this.Id);
                continue;
            }

            if (DataMailboxProvider.TryParseConfiguration(i, luaMailboxProviderTable, this.Id, LOG, out var mailboxProvider))
                this.mailboxProviders.Add(mailboxProvider);
            else
                LOG.LogWarning("The table 'MAILBOX_PROVIDERS' entry at index {Index} does not contain a valid mail server (config plugin id: {ConfigPluginId}).", i, this.Id);
        }
    }

    private void TryReadUserAPIKeyPrompt(LuaTable mainTable)
    {
        if (!mainTable.TryGetValue("USER_API_KEY_PROMPT", out var promptValue) || !promptValue.TryRead<LuaTable>(out var promptTable))
            return;

        if (DataUserAPIKeyPrompt.TryParseConfiguration(promptTable, this.Id, out var prompt))
            this.userAPIKeyPrompts.Add(prompt);
    }
}