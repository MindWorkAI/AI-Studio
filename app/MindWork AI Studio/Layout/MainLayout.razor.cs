using AIStudio.Dialogs;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.AIJobs;
using AIStudio.Tools.AssistantSessions;
using AIStudio.Tools.Imports;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Security;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;
using AIStudio.Tools.Web;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

using DialogOptions = AIStudio.Dialogs.DialogOptions;
using EnterpriseEnvironment = AIStudio.Tools.EnterpriseEnvironment;

namespace AIStudio.Layout;

public partial class MainLayout : LayoutComponentBase, IMessageBusReceiver, ILang, IDisposable
{
    [Inject]
    private SettingsManager SettingsManager { get; init; } = null!;
    
    [Inject]
    private MessageBus MessageBus { get; init; } = null!;
    
    [Inject]
    private IDialogService DialogService { get; init; } = null!;
    
    [Inject]
    private RustService RustService { get; init; } = null!;

    [Inject]
    private UpdatePolicy UpdatePolicy { get; init; } = null!;

    [Inject]
    private NewestInstalledVersion NewestInstalledVersion { get; init; } = null!;

    [Inject]
    private AIJobService AIJobService { get; init; } = null!;

    [Inject]
    private AssistantSessionService AssistantSessionService { get; init; } = null!;

    [Inject]
    private MediaTranscriptionService MediaTranscriptionService { get; init; } = null!;

    [Inject]
    private WebContentImportService WebContentImportService { get; init; } = null!;

    [Inject]
    private ISnackbar Snackbar { get; init; } = null!;
    
    [Inject]
    private NavigationManager NavigationManager { get; init; } = null!;
    
    [Inject]
    private ILogger<MainLayout> Logger { get; init; } = null!;
    
    [Inject]
    private MudTheme ColorTheme { get; init; } = null!;

    [Inject]
    private DataSourceEmbeddingService DataSourceEmbeddingService { get; init; } = null!;

    [Inject]
    private DataRestoreService DataRestoreService { get; init; } = null!;

    [Inject]
    private CircuitStateService CircuitState { get; init; } = null!;

    [Inject]
    private IJSRuntime JsRuntime { get; init; } = null!;
    
    private ILanguagePlugin Lang { get; set; } = PluginFactory.BaseLanguage;

    private FileExportNotifications FileExportNotifications => field ??= new(this.Snackbar);

    private string PaddingLeft => this.navBarOpen ? $"padding-left: {NAVBAR_EXPANDED_WIDTH_INT - NAVBAR_COLLAPSED_WIDTH_INT}em;" : "padding-left: 0em;";
    
    private const int NAVBAR_COLLAPSED_WIDTH_INT = 4;
    private const int NAVBAR_EXPANDED_WIDTH_INT = 10;
    private static readonly string NAVBAR_COLLAPSED_WIDTH = $"{NAVBAR_COLLAPSED_WIDTH_INT}em";
    private static readonly string NAVBAR_EXPANDED_WIDTH = $"{NAVBAR_EXPANDED_WIDTH_INT}em";
    
    private bool navBarOpen;
    private bool performingUpdate;
    private UpdateResponse? currentUpdateResponse;
    private MudMarkdownThemeProvider themeProvider = null!;
    private bool useDarkMode;
    private bool startupCompleted;
    private bool settingsWriteProtectionWarningShown;
    private readonly SemaphoreSlim mandatoryInfoDialogSemaphore = new(1, 1);
    private readonly SemaphoreSlim promptInjectionDialogSemaphore = new(1, 1);
    private readonly SemaphoreSlim dataRestorePendingDialogSemaphore = new(1, 1);

    private DataSourceEmbeddingOverview embeddingOverview = DataSourceEmbeddingOverview.Create([]);
    private IReadOnlyCollection<NavBarItem> navItems = [];
    private NavBarItem embeddingItem = new (string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, false);
    private bool showEmbeddingStatusIcon;
    
    #region Overrides of ComponentBase

    protected override async Task OnInitializedAsync()
    {
        this.NavigationManager.RegisterLocationChangingHandler(this.OnLocationChanging);
        this.MediaTranscriptionService.StateChanged += this.OnImportStateChanged;
        this.WebContentImportService.StateChanged += this.OnImportStateChanged;
        this.DataRestoreService.StateChanged += this.OnDataRestoreStateChanged;
        
        //
        // We use the Tauri API (Rust) to get the data and config directories
        // for this app.
        //
        var dataDir = await this.RustService.GetDataDirectory();
        var configDir = await this.RustService.GetConfigDirectory();
        
        this.Logger.LogInformation($"The data directory is: '{dataDir}'");
        this.Logger.LogInformation($"The config directory is: '{configDir}'");
        
        // Store the directories in the settings manager:
        SettingsManager.ConfigDirectory = configDir;
        SettingsManager.DataDirectory = dataDir;
        Directory.CreateDirectory(SettingsManager.DataDirectory);
        
        //
        // Read the user language from Rust:
        //
        var userLanguage = await this.RustService.ReadUserLanguage();
        var userName = await this.RustService.ReadUserName();
        this.Logger.LogInformation($"The OS says '{userLanguage}' is the user language.");
        this.Logger.LogInformation($"The OS says '{userName}' is the username.");
        
        // Ensure that all settings are loaded:
        await this.SettingsManager.LoadSettings();
        await this.DataSourceEmbeddingService.QueueAllInternalDataSourcesIfAutomaticRefreshAsync();
        
        // Register this component with the message bus:
        this.MessageBus.RegisterComponent(this, this.CircuitState);
        this.MessageBus.ApplyFilters(this, [],
        [
            Event.UPDATE_AVAILABLE, Event.CONFIGURATION_CHANGED, Event.COLOR_THEME_CHANGED, Event.ADDRESS_FORM_CHANGED, Event.SHOW_ERROR,
            Event.SHOW_WARNING, Event.SHOW_SUCCESS, Event.SHOW_INFO, Event.SHOW_PROMPT_INJECTION_ALERT, Event.STARTUP_PLUGIN_SYSTEM, Event.PLUGINS_RELOADED,
            Event.SHOW_FILE_EXPORT_RUNNING, Event.SHOW_FILE_EXPORT_SUCCESS, Event.HIDE_FILE_EXPORT_RUNNING, Event.HIDE_NOTIFICATION,
            Event.INSTALL_UPDATE, Event.STARTUP_COMPLETED, Event.AI_JOB_CHANGED, Event.AI_JOB_FINISHED,
            Event.CHAT_GENERATION_CHANGED, Event.RAG_EMBEDDING_STATUS_CHANGED,Event.ASSISTANT_SESSION_CHANGED, 
            Event.ASSISTANT_SESSION_FINISHED,
        ]);
        
        // Set the snackbar for the update service:
        UpdateService.MarkBlazorReady();
        TemporaryChatService.Initialize();
        
        // Should the navigation bar be open by default?
        if(this.SettingsManager.ConfigurationData.App.NavigationBehavior is NavBehavior.ALWAYS_EXPAND)
            this.navBarOpen = true;

        // Solve issue https://github.com/MudBlazor/MudBlazor/issues/11133:
        MudGlobal.TooltipDefaults.Duration = TimeSpan.Zero;
        
        // Send a message to start the plugin system:
        await this.MessageBus.SendMessage<bool>(this, Event.STARTUP_PLUGIN_SYSTEM);
        
        await this.themeProvider.WatchSystemDarkModeAsync(this.SystemThemeChanged);
        this.CircuitState.ConnectionRestored += this.OnConnectionRestored;
        await this.UpdateThemeConfiguration();
        this.LoadNavItems();
        this.LoadEmbeddingItem();

        await base.OnInitializedAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        //
        // After a reload of the page, the plugins are already running and do not report
        // again. The document would keep the language of the HTML template then:
        //
        if (firstRender)
            await this.SetDocumentLanguageAsync(await this.SettingsManager.GetActiveLanguagePlugin());

        await base.OnAfterRenderAsync(firstRender);
    }

    #endregion

    /// <summary>
    /// Tells the browser in which language the user interface is written. The browser needs this, e.g.,
    /// to hyphenate texts by the rules of that language, and screen readers need it to pronounce them.
    /// </summary>
    /// <param name="language">The active language plugin.</param>
    private async Task SetDocumentLanguageAsync(ILanguagePlugin language)
    {
        // Without a language plugin, the user interface shows the English texts of the code:
        var ietfTag = string.IsNullOrWhiteSpace(language.IETFTag) ? "en" : language.IETFTag;
        await this.JsRuntime.TryInvokeVoidAsync(this.CircuitState, "setDocumentLanguage", ietfTag);
    }

    private void ShowSettingsWriteProtectionWarning()
    {
        if(!this.SettingsManager.SettingsWriteBlocked || this.settingsWriteProtectionWarningShown)
            return;

        this.settingsWriteProtectionWarningShown = true;
        var reason = this.SettingsManager.SettingsWriteBlockReason;
        var message = reason switch
        {
            SettingsWriteBlockReason.VERSION_NEWER_THAN_APP => TA("Your settings were created by a newer AI Studio version. This older version does not save changes to your settings, but it saves your chats as usual. Your settings are back once you use that newer version or a later one."),
            SettingsWriteBlockReason.VERSION_MISSING => TA("Your settings file does not contain a settings-format version. Changes in this session will not be saved to avoid overwriting your settings. Please check for updates or contact support."),
            SettingsWriteBlockReason.VERSION_UNKNOWN => TA("AI Studio does not recognize your settings-format version. Changes in this session will not be saved to avoid overwriting your settings. Please check for updates or contact support."),
            SettingsWriteBlockReason.FILE_UNREADABLE => TA("AI Studio could not read your settings file. Changes in this session will not be saved to avoid overwriting recoverable settings. Please check for updates or contact support."),
            SettingsWriteBlockReason.CURRENT_VERSION_INVALID => TA("AI Studio found the current settings format but could not load it safely. Changes in this session will not be saved. Please check for updates or contact support."),
            _ => TA("AI Studio cannot safely save settings in this session. Please check for updates or contact support."),
        };
        message = $"{message} {T("Reason")}: {reason}";

        this.Snackbar.Add(message, Severity.Warning, config =>
        {
            config.Icon = AppIcons.WARNING;
            config.IconSize = Size.Large;
            config.VisibleStateDuration = 32_000;
            config.HideTransitionDuration = 600;
            config.Action = T("Check for updates");
            config.ActionVariant = Variant.Filled;

            // MudBlazor keeps a snackbar with an action until the user closes it; this one disappears after its time:
            config.RequireInteraction = false;
            config.OnClick = async _ =>
            {
                await this.MessageBus.SendMessage<bool>(this, Event.USER_SEARCH_FOR_UPDATE);
            };
        });
    }

    #region Implementation of ILang

    /// <inheritdoc />
    public string T(string fallbackEN) => this.GetText(this.Lang, fallbackEN);

    /// <inheritdoc />
    public string T(string fallbackEN, string? typeNamespace, string? typeName) => this.GetText(this.Lang, fallbackEN, typeNamespace, typeName);

    #endregion

    /// <summary>
    /// Gets a text which addresses the reader, in the form of address the person chose; see I18N.AddressForm.
    /// </summary>
    /// <param name="fallbackEN">The text in English (US).</param>
    /// <returns>The text from the language plugin or the English text.</returns>
    public string TA(string fallbackEN) => this.GetText(this.Lang, fallbackEN, addressForm: I18N.I.AddressForm);

    #region Implementation of IMessageBusReceiver

    public string ComponentName => nameof(MainLayout);
    
    public async Task ProcessMessage<TMessage>(ComponentBase? sendingComponent, Event triggeredEvent, TMessage? data)
    {
        await this.InvokeAsync(async () =>
        {
            switch (triggeredEvent)
            {
                case Event.INSTALL_UPDATE:
                    if (data is UpdateResponse updateToInstall)
                        await this.InstallUpdate(updateToInstall.NewVersion);

                    break;
                
                case Event.UPDATE_AVAILABLE:
                    if (data is UpdateResponse updateResponse)
                    {
                        this.currentUpdateResponse = updateResponse;
                        var message = await this.UpdatePolicy.HoldsBackAutomaticInstallationAsync(updateResponse.NewVersion)
                            ? T("An update to version {0} is available. AI Studio does not install it by itself, because this version was already installed on this computer or its installation failed.")
                            : T("An update to version {0} is available.");

                        message = string.Format(message, updateResponse.NewVersion);
                        this.Snackbar.Add(message, Severity.Info, config =>
                        {
                            config.Icon = AppIcons.APP_UPDATE;
                            config.IconSize = Size.Large;
                            config.HideTransitionDuration = 600;
                            config.VisibleStateDuration = 32_000;
                            config.OnClick = async _ =>
                            {
                                await this.ShowUpdateDialog();
                            };
                            config.Action = T("Show details");
                            config.ActionVariant = Variant.Filled;

                            // MudBlazor keeps a snackbar with an action until the user closes it; this one disappears after its time:
                            config.RequireInteraction = false;
                        });
                    }

                    break;

                case Event.CONFIGURATION_CHANGED:
                    if (this.SettingsManager.ConfigurationData.App.NavigationBehavior is NavBehavior.ALWAYS_EXPAND)
                        this.navBarOpen = true;
                    else
                        this.navBarOpen = false;

                    await this.UpdateThemeConfiguration();
                    this.LoadNavItems();
                    this.LoadEmbeddingItem();
                    this.StateHasChanged();
                    if (this.startupCompleted)
                        this.EnsureMandatoryInfosAcceptedAsync().Observe($"{nameof(MainLayout)}: mandatory infos after a configuration change");
                    break;

                case Event.COLOR_THEME_CHANGED:
                case Event.ADDRESS_FORM_CHANGED:
                    this.StateHasChanged();
                    break;

                case Event.AI_JOB_CHANGED:
                case Event.AI_JOB_FINISHED:
                case Event.CHAT_GENERATION_CHANGED:
                case Event.ASSISTANT_SESSION_CHANGED:
                case Event.ASSISTANT_SESSION_FINISHED:
                    this.LoadNavItems();
                    this.StateHasChanged();
                    break;

                case Event.SHOW_SUCCESS:
                    if (data is DataSuccessMessage success)
                        success.Show(this.Snackbar);

                    break;

                case Event.SHOW_PROMPT_INJECTION_ALERT:
                    if (data is PromptInjectionAlertMessage promptInjectionAlert)
                        await this.ShowPromptInjectionAlertAsync(promptInjectionAlert);

                    break;

                case Event.SHOW_ERROR:
                    if (data is DataErrorMessage error)
                        error.Show(this.Snackbar);

                    break;

                case Event.SHOW_WARNING:
                    if (data is DataWarningMessage warning)
                        warning.Show(this.Snackbar);

                    break;

                case Event.SHOW_INFO:
                    if (data is DataInfoMessage info)
                        info.Show(this.Snackbar);

                    break;

                case Event.SHOW_FILE_EXPORT_RUNNING:
                    if (data is DataFileExportRunningMessage exportRunning)
                        this.FileExportNotifications.ShowRunning(exportRunning);

                    break;

                case Event.SHOW_FILE_EXPORT_SUCCESS:
                    if (data is DataFileExportSuccessMessage exportSuccess)
                        this.FileExportNotifications.ShowSuccess(exportSuccess, this.SettingsManager.ConfigurationData.App.CloseExportMessagesAutomatically);

                    break;

                case Event.HIDE_NOTIFICATION:
                    if (data is string notificationKey)
                        this.Snackbar.RemoveByKey(notificationKey);

                    break;

                case Event.HIDE_FILE_EXPORT_RUNNING:
                    if (data is DataFileExportRunningMessage exportFinished)
                        this.FileExportNotifications.HideRunning(exportFinished);

                    break;

                case Event.STARTUP_PLUGIN_SYSTEM:
                    Task.Run(async () =>
                    {
                        // Set up the plugin system:
                        if (PluginFactory.Setup())
                        {
                            // Ensure that all internal plugins are present:
                            await PluginFactory.EnsureInternalPlugins();

                            //
                            // Check if there is an enterprise configuration plugin to download:
                            //
                            // Every deferred environment matters here: each one is a configuration
                            // to download, so this is the one place which uses all of them.
                            var enterpriseEnvironments = this.MessageBus
                                .TakeDeferredMessages<EnterpriseEnvironment>(Event.STARTUP_ENTERPRISE_ENVIRONMENT)
                                .Where(env => env != default)
                                .ToList();
                            
                            var failedDeferredConfigIds = new HashSet<Guid>();
                            foreach (var env in enterpriseEnvironments)
                            {
                                var wasDownloadSuccessful = await PluginFactory.TryDownloadingConfigPluginAsync(env.ConfigurationId, env.ConfigurationServerUrl);
                                if (!wasDownloadSuccessful)
                                {
                                    failedDeferredConfigIds.Add(env.ConfigurationId);
                                    this.Logger.LogWarning("Failed to download deferred enterprise configuration '{ConfigId}' during startup. Keeping managed plugins unchanged.", env.ConfigurationId);
                                }
                            }

                            if (EnterpriseEnvironmentService.HasValidEnterpriseSnapshot)
                            {
                                var activeConfigIds = EnterpriseEnvironmentService.CURRENT_ENVIRONMENTS
                                    .Select(env => env.ConfigurationId)
                                    .ToHashSet();
                                
                                PluginFactory.RemoveUnreferencedManagedConfigurationPlugins(activeConfigIds);
                                if (failedDeferredConfigIds.Count > 0)
                                    this.Logger.LogWarning("Deferred startup updates failed for {FailedCount} enterprise configuration(s). Those configurations were kept unchanged.", failedDeferredConfigIds.Count);
                            }

                            // Initialize the enterprise encryption service for decrypting API keys:
                            await PluginFactory.InitializeEnterpriseEncryption(this.RustService);

                            // Load and start all plugins. Each plugin has a time limit of its own,
                            // so a slow one cannot keep the others from starting:
                            await PluginFactory.LoadAll();

                            // Set up hot reloading for plugins:
                            PluginFactory.SetUpHotReloading();
                            await this.MessageBus.SendMessage<bool>(this, Event.STARTUP_COMPLETED);
                        }
                    }).Observe($"{nameof(MainLayout)}: setting up the plugin system");
                    break;

                case Event.PLUGINS_RELOADED:
                    this.Lang = await this.SettingsManager.GetActiveLanguagePlugin();
                    I18N.Init(this.Lang);
                    await this.SetDocumentLanguageAsync(this.Lang);
                    this.ShowSettingsWriteProtectionWarning();
                    this.LoadNavItems();
                    this.LoadEmbeddingItem();

                    await this.InvokeAsync(this.StateHasChanged);
                    if (this.startupCompleted)
                        this.EnsureMandatoryInfosAcceptedAsync().Observe($"{nameof(MainLayout)}: mandatory infos after a plugin reload");
                    break;

                case Event.STARTUP_COMPLETED:
                    this.startupCompleted = true;
                    this.ShowStartupDialogsAsync().Observe($"{nameof(MainLayout)}: dialogs after the startup");
                    break;

                case Event.RAG_EMBEDDING_STATUS_CHANGED:
                    this.LoadNavItems();
                    this.LoadEmbeddingItem();
                    this.StateHasChanged();
                    break;
            }
        });
    }

    private async Task ShowPromptInjectionAlertAsync(PromptInjectionAlertMessage alert)
    {
        await this.promptInjectionDialogSemaphore.WaitAsync();
        try
        {
            if (!this.SettingsManager.ConfigurationData.App.ShowPromptInjectionAlert)
                return;

            var dialogParameters = new DialogParameters<PromptInjectionAlertDialog>
            {
                { x => x.Alert, alert },
            };

            var dialogReference = await this.DialogService.ShowAsync<PromptInjectionAlertDialog>(
                T("Security notice"),
                dialogParameters,
                DialogOptions.FULLSCREEN);

            await dialogReference.Result;
        }
        finally
        {
            this.promptInjectionDialogSemaphore.Release();
        }
    }

    public Task<MessageBusAnswer<TResult>> ProcessMessageWithResult<TPayload, TResult>(ComponentBase? sendingComponent, Event triggeredEvent, TPayload? data)
    {
        return Task.FromResult(MessageBusAnswer<TResult>.NONE);
    }

    #endregion

    private void LoadNavItems()
    {
        this.navItems = new List<NavBarItem>(this.GetNavItems());
    }

    /// <summary>Refreshes navigation activity colors when an import changes state, the transcription of a media file or the loading of web content.</summary>
    private void OnImportStateChanged(ImportOwner owner)
    {
        this.InvokeAsync(() =>
        {
            this.LoadNavItems();
            this.StateHasChanged();
        }).Observe($"{nameof(MainLayout)}: refreshing the navigation after an import change");
    }
    
    private IEnumerable<NavBarItem> GetNavItems()
    {
        var palette = this.ColorTheme.GetCurrentPalette(this.SettingsManager);
        var activityIndicatorLightColor = this.ColorTheme.ActivityIndicatorLightColor;
        var activityIndicatorDarkColor = this.ColorTheme.ActivityIndicatorDarkColor;
        var defaultLightColor = palette.DarkLighten;
        var defaultDarkColor = palette.GrayLight;
        var mediaSnapshots = this.MediaTranscriptionService.GetSnapshots();
        var hasActiveChatMedia = mediaSnapshots.Any(snapshot => snapshot is { IsBusy: true, Owner.Kind: ImportOwnerKind.CHAT });
        var hasActiveAssistantMedia = mediaSnapshots.Any(snapshot => snapshot is { IsBusy: true, Owner.Kind: ImportOwnerKind.ASSISTANT or ImportOwnerKind.VISUAL_BRIEFING });
        var hasActiveChatWork = this.AIJobService.HasActiveJobs || hasActiveChatMedia;
        var hasActiveWebContentImport = this.WebContentImportService.GetSnapshots().Count > 0;
        var hasActiveAssistantWork = this.AssistantSessionService.HasActiveSessions || hasActiveAssistantMedia || hasActiveWebContentImport;
        var chatLightColor = hasActiveChatWork ? activityIndicatorLightColor : defaultLightColor;
        var chatDarkColor = hasActiveChatWork ? activityIndicatorDarkColor : defaultDarkColor;
        var assistantsLightColor = hasActiveAssistantWork ? activityIndicatorLightColor : defaultLightColor;
        var assistantsDarkColor = hasActiveAssistantWork ? activityIndicatorDarkColor : defaultDarkColor;

        //
        // A chat or an assistant may wait for the confirmation of a tool call while the user works
        // elsewhere. Its icon then turns orange on every page, which wins over the color of activity:
        // waiting for the user is the very reason the work does not go on.
        //
        var waitingLightColor = this.ColorTheme.PaletteLight.Warning.Value;
        var waitingDarkColor = this.ColorTheme.PaletteDark.Warning.Value;
        if (this.AIJobService.IsAnyChatWaitingForToolApproval)
        {
            chatLightColor = waitingLightColor;
            chatDarkColor = waitingDarkColor;
        }

        if (this.AssistantSessionService.IsAnySessionWaitingForToolApproval)
        {
            assistantsLightColor = waitingLightColor;
            assistantsDarkColor = waitingDarkColor;
        }

        yield return new(T("Home"), AppIcons.HOME, defaultLightColor, defaultDarkColor, Routes.HOME, true);
        yield return new(T("Chat"), AppIcons.CHAT, chatLightColor, chatDarkColor, Routes.CHAT, false);
        yield return new(T("Assistants"), AppIcons.ASSISTANTS, assistantsLightColor, assistantsDarkColor, Routes.ASSISTANTS, false);

        if (PreviewFeatures.PRE_WRITER_MODE_2024.IsEnabled(this.SettingsManager))
            yield return new(T("Writer"), AppIcons.WRITER, defaultLightColor, defaultDarkColor, Routes.WRITER, false);

        yield return new(T("Plugins"), AppIcons.PLUGIN, defaultLightColor, defaultDarkColor, Routes.PLUGINS, false);
        yield return new(T("Supporters"), AppIcons.SUPPORTERS, this.ColorTheme.PaletteLight.Error.Value, this.ColorTheme.PaletteDark.ErrorLighten, Routes.SUPPORTERS, false);
        yield return new(T("Information"), AppIcons.INFO, defaultLightColor, defaultDarkColor, Routes.ABOUT, false);
        yield return new(T("Settings"), AppIcons.SETTINGS, defaultLightColor, defaultDarkColor, Routes.SETTINGS, false);
    }

    private void LoadEmbeddingItem()
    {
        this.embeddingOverview = this.DataSourceEmbeddingService.GetOverview();

        //
        // The entry is shown whenever local RAG is available, in every state. Hiding it while
        // nothing was running looked tidier, but a data source which was just added has no status
        // yet: the service creates one when the run begins. The icon was therefore missing during
        // the very moment the user was waiting for it. What the entry does communicate is its
        // state, through the icon below.
        //
        // The preview feature is what gates it now. The route itself is not gated, so without this
        // check, users who have no RAG at all would get a navigation entry for it.
        //
        this.showEmbeddingStatusIcon = PreviewFeatures.PRE_RAG_2024.IsEnabled(this.SettingsManager);

        var palette = this.ColorTheme.GetCurrentPalette(this.SettingsManager);
        (string icon, string lightcolor, string darkcolor) embeddingIcon = this.embeddingOverview.State switch
        {
            DataSourceEmbeddingState.QUEUED => (AppIcons.EMBEDDING_IN_PROGRESS, palette.Info.Value, "#1976d2"),
            DataSourceEmbeddingState.RUNNING => (AppIcons.EMBEDDING_IN_PROGRESS, palette.Warning.Value, "#d29f00"),
            _ when this.embeddingOverview.Health is DataSourceEmbeddingHealth.ERROR => (AppIcons.ERROR, palette.Error.Value, "#d32f2f"),
            _ when this.embeddingOverview.Health is DataSourceEmbeddingHealth.WARNING => (AppIcons.WARNING, palette.Warning.Value, "#d29f00"),

            // Nothing to do: the entry keeps the colors of its neighbors, so a permanently visible
            // icon does not draw attention while there is nothing to attend to:
            _ => (AppIcons.DATA_SOURCES_UP_TO_DATE, palette.DarkLighten, palette.GrayLight),
        };
        this.embeddingItem = new NavBarItem(T("Data sources"), embeddingIcon.icon, embeddingIcon.lightcolor, embeddingIcon.darkcolor, Routes.EMBEDDINGS, false);
    }
    
    /// <remarks>
    /// Speaks of neither files nor mails: the overview sums up data sources of every kind.
    /// </remarks>
    private string EmbeddingNavigationTooltip => this.embeddingOverview.State switch
    {
        DataSourceEmbeddingState.QUEUED => T("Embeddings are waiting to be processed."),
        DataSourceEmbeddingState.RUNNING => string.Format(
            T("Embeddings are running: {0} of {1} are indexed."),
            this.embeddingOverview.IndexedDocuments.CompactCount(),
            this.embeddingOverview.TotalDocuments.CompactCount()),
        _ when this.embeddingOverview.Health is DataSourceEmbeddingHealth.ERROR => this.embeddingOverview.FailedDocuments > 0
            ? string.Format(T("Some embeddings failed: {0} could not be indexed."), this.embeddingOverview.FailedDocuments.CompactCount())
            : T("Some embeddings failed and need attention."),
        _ when this.embeddingOverview.Health is DataSourceEmbeddingHealth.WARNING && this.embeddingOverview.AttentionDataSources == 1 =>
            T("One data source needs attention."),
        _ when this.embeddingOverview.Health is DataSourceEmbeddingHealth.WARNING =>
            string.Format(T("{0} data sources need attention."), this.embeddingOverview.AttentionDataSources.CompactCount()),

        // The entry is always visible, so its resting state needs words as well. An empty tooltip
        // would leave the user guessing what the icon is there for:
        _ => T("All data sources are up to date.")
    };

    private async Task ShowUpdateDialog()
    {
        if (!this.UpdatePolicy.AllowsInstallations)
            return;

        if(this.currentUpdateResponse is null)
            return;
        
        //
        // Replace the fir line with `# Changelog`:
        //
        var changelog = this.currentUpdateResponse.Value.Changelog;
        if (!string.IsNullOrWhiteSpace(changelog))
        {
            var lines = changelog.Split('\n');
            if (lines.Length > 0)
                lines[0] = "# Changelog";
            
            changelog = string.Join('\n', lines);
        }
        
        var updatedResponse = this.currentUpdateResponse.Value with { Changelog = changelog };
        var dialogParameters = new DialogParameters<UpdateDialog>
        {
            { x => x.UpdateResponse, updatedResponse }
        };

        var dialogReference = await this.DialogService.ShowAsync<UpdateDialog>(T("Update"), dialogParameters, DialogOptions.FULLSCREEN_NO_HEADER);
        var dialogResult = await dialogReference.Result;
        if (dialogResult is null || dialogResult.Canceled)
            return;

        await this.InstallUpdate(updatedResponse.NewVersion);
    }

    /// <summary>
    /// Installs the available update, while a notice hides the app.
    /// </summary>
    /// <remarks>
    /// On success, the runtime stops this server before it installs the update, and then restarts the app, so the
    /// notice stays until the end. When the runtime answers, it did not install the update, and the app keeps running.
    /// </remarks>
    /// <param name="newVersion">The version of the update.</param>
    private async Task InstallUpdate(string newVersion)
    {
        if (!this.UpdatePolicy.AllowsInstallations)
            return;

        this.performingUpdate = true;
        this.StateHasChanged();

        // Should the new version not even start, the older one, once it is back, still knows that it was here:
        await this.NewestInstalledVersion.RememberInstallationAsync(newVersion);

        try
        {
            await this.RustService.InstallUpdate();
            await this.NewestInstalledVersion.ForgetInstallationAsync();
        }
        catch (Exception e)
        {
            this.Logger.LogError(e, "Failed to ask the runtime to install the update.");
        }

        this.Logger.LogWarning("The runtime did not install the update.");
        this.performingUpdate = false;
        this.StateHasChanged();
        await this.MessageBus.SendError(new(AppIcons.ERROR, TA("AI Studio could not install the update. Please try again later.")));
    }
    
    private async ValueTask OnLocationChanging(LocationChangingContext context)
    {
        //
        // When the chat page shows the last open chat again, leaving it loses nothing until AI Studio
        // closes: an unsaved chat is kept in memory, see LastOpenChatService, and so are the chat
        // template and the message of a new chat without a thread. Starting another chat still asks
        // the user.
        //
        if (this.SettingsManager.ConfigurationData.Chat.ReturnBehavior.ReopensLastChat)
            return;

        if (await MessageBus.INSTANCE.SendMessageUseFirstResult<bool, bool>(this, Event.HAS_CHAT_UNSAVED_CHANGES))
        {
            var dialogParameters = new DialogParameters<ConfirmDialog>
            {
                { x => x.Message, TA("Are you sure you want to leave the chat page? All unsaved changes will be lost.") },
            };
        
            var dialogReference = await this.DialogService.ShowAsync<ConfirmDialog>(T("Leave Chat Page"), dialogParameters, DialogOptions.FULLSCREEN);
            var dialogResult = await dialogReference.Result;
            if (dialogResult is null || dialogResult.Canceled)
            {
                context.PreventNavigation();
                return;
            }

            // User accepted to leave the chat page, reset the chat state:
            await MessageBus.INSTANCE.SendMessage<bool>(this, Event.RESET_CHAT_STATE);
        }
    }
    
    /// <summary>
    /// True, when the user wants AI Studio to follow the light or dark mode of the operating system.
    /// </summary>
    /// <remarks>
    /// This also decides whether the MudThemeProvider watches the operating system at all. On a system
    /// change, the provider takes the new mode into its own state first and calls our handler only
    /// afterward, so the handler cannot prevent it. Nor can a new render of this layout undo it: the
    /// provider takes over its IsDarkMode parameter only when that value changes, and with a fixed theme,
    /// it never does. Were the provider watching while the user chose a fixed theme, MudBlazor would show
    /// the colors of the system from the next render on, while the rest of the app kept the chosen ones.
    /// </remarks>
    private bool FollowSystemTheme => this.SettingsManager.ConfigurationData.App.PreferredTheme is Themes.SYSTEM;

    private async Task SystemThemeChanged(bool isDark)
    {
        this.Logger.LogInformation($"The system theme changed to {(isDark ? "dark" : "light")}.");
        await this.UpdateThemeConfiguration();
    }

    /// <summary>
    /// Reads the color theme anew once the browser connection of this circuit returned.
    /// </summary>
    /// <remarks>
    /// The browser reports a change of the system theme exactly once. Blazor drops that report while the
    /// connection is down, which happens when the machine switches its theme during sleep and wakes up
    /// again. Since the circuit survives the sleep (cf. the retention settings in Program.cs), no reload
    /// reads the theme anew either, so AI Studio would keep the theme it had before the sleep.
    /// <br/><br/>
    /// The update is deliberately not awaited: this handler runs while Blazor is still completing the
    /// reconnection, and the answer to the JavaScript call inside can only arrive afterward.
    /// </remarks>
    private void OnConnectionRestored()
    {
        this.InvokeAsync(this.UpdateThemeConfiguration).Observe($"{nameof(MainLayout)}: reading the color theme after the connection returned");
    }

    private async Task UpdateThemeConfiguration()
    {
        if (this.FollowSystemTheme)
            this.useDarkMode = await this.themeProvider.GetSystemDarkModeAsync();
        else
            this.useDarkMode = this.SettingsManager.ConfigurationData.App.PreferredTheme == Themes.DARK;

        this.SettingsManager.IsDarkMode = this.useDarkMode;
        await this.MessageBus.SendMessage<bool>(this, Event.COLOR_THEME_CHANGED);
        this.StateHasChanged();
    }

    /// <summary>
    /// Shows what the user has to see once the plugins started: the mandatory infos first, then how a
    /// restore of a backup went.
    /// </summary>
    private async Task ShowStartupDialogsAsync()
    {
        await this.EnsureMandatoryInfosAcceptedAsync();
        await this.ShowDataRestoreReportAsync();
        await this.ShowDataRestorePendingDialogAsync();
    }

    /// <summary>
    /// Asks for the restart as soon as a restore is prepared.
    /// </summary>
    private void OnDataRestoreStateChanged()
    {
        if (this.DataRestoreService.IsRestorePending)
            this.InvokeAsync(this.ShowDataRestorePendingDialogAsync).Observe($"{nameof(MainLayout)}: asking for the restart which applies a restore");
    }

    /// <summary>
    /// Blocks AI Studio while a prepared restore waits for the restart, since whatever changes until
    /// then would be lost.
    /// </summary>
    private async Task ShowDataRestorePendingDialogAsync()
    {
        if (!await this.dataRestorePendingDialogSemaphore.WaitAsync(0))
            return;

        try
        {
            await this.DataRestoreService.StartupStateLoaded;
            if (!this.DataRestoreService.IsRestorePending)
                return;

            var dialogReference = await this.DialogService.ShowAsync<DataRestorePendingDialog>(T("Restore of a Backup"), DialogOptions.BLOCKING_FULLSCREEN);
            await dialogReference.Result;
        }
        finally
        {
            this.dataRestorePendingDialogSemaphore.Release();
        }
    }

    /// <summary>
    /// Tells how the runtime applied a restore at this start, and what remains to do.
    /// </summary>
    private async Task ShowDataRestoreReportAsync()
    {
        await this.DataRestoreService.StartupStateLoaded;
        if (this.DataRestoreService.Report is not { } report)
            return;

        var dialogParameters = new DialogParameters<DataRestoreReportDialog>
        {
            { x => x.Report, report },
            { x => x.OpenPoints, await this.DataRestoreService.CollectOpenPointsAsync() },
        };

        var dialogReference = await this.DialogService.ShowAsync<DataRestoreReportDialog>(T("Restore of a Backup"), dialogParameters, DialogOptions.FULLSCREEN);
        await dialogReference.Result;
        this.DataRestoreService.ForgetReport();
    }

    private async Task EnsureMandatoryInfosAcceptedAsync()
    {
        if (!await this.mandatoryInfoDialogSemaphore.WaitAsync(0))
            return;

        try
        {
            while (true)
            {
                var pendingInfos = this.GetPendingMandatoryInfos().ToList();
                if (pendingInfos.Count == 0)
                    return;

                foreach (var info in pendingInfos)
                {
                    var wasAccepted = await this.ShowMandatoryInfoDialog(info);
                    if (!wasAccepted)
                    {
                        await this.RustService.ExitApplication();
                        return;
                    }

                    await this.StoreMandatoryInfoAcceptance(info);
                }
            }
        }
        finally
        {
            this.mandatoryInfoDialogSemaphore.Release();
        }
    }

    private IEnumerable<DataMandatoryInfo> GetPendingMandatoryInfos()
    {
        return PluginFactory.GetMandatoryInfos()
            .Where(info =>
            {
                var acceptance = this.SettingsManager.ConfigurationData.MandatoryInformation.FindAcceptance(info.Id);
                return acceptance is null || !string.Equals(acceptance.AcceptedHash, info.AcceptanceHash, StringComparison.Ordinal);
            });
    }

    private async Task<bool> ShowMandatoryInfoDialog(DataMandatoryInfo info)
    {
        var acceptance = this.SettingsManager.ConfigurationData.MandatoryInformation.FindAcceptance(info.Id);
        var dialogParameters = new DialogParameters<MandatoryInfoDialog>
        {
            { x => x.Info, info },
            { x => x.Acceptance, acceptance },
        };

        var dialogReference = await this.DialogService.ShowAsync<MandatoryInfoDialog>(info.Title, dialogParameters, DialogOptions.BLOCKING_FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        return dialogResult is { Canceled: false, Data: true };
    }

    private async Task StoreMandatoryInfoAcceptance(DataMandatoryInfo info)
    {
        var acceptances = this.SettingsManager.ConfigurationData.MandatoryInformation.Acceptances;
        var acceptance = new DataMandatoryInfoAcceptance
        {
            InfoId = info.Id,
            AcceptedVersion = info.VersionText,
            AcceptedHash = info.AcceptanceHash,
            AcceptedAtUtc = DateTimeOffset.UtcNow,
            EnterpriseConfigurationPluginId = info.EnterpriseConfigurationPluginId,
        };

        var existingIndex = acceptances.FindIndex(item => item.InfoId == info.Id);
        if (existingIndex >= 0)
            acceptances[existingIndex] = acceptance;
        else
            acceptances.Add(acceptance);

        await this.SettingsManager.StoreSettings();
    }
    
    #region Implementation of IDisposable

    public void Dispose()
    {
        this.MediaTranscriptionService.StateChanged -= this.OnImportStateChanged;
        this.WebContentImportService.StateChanged -= this.OnImportStateChanged;
        this.DataRestoreService.StateChanged -= this.OnDataRestoreStateChanged;
        this.CircuitState.ConnectionRestored -= this.OnConnectionRestored;
        this.MessageBus.Unregister(this);
        this.mandatoryInfoDialogSemaphore.Dispose();
        this.dataRestorePendingDialogSemaphore.Dispose();
    }

    #endregion
}