using System.Text;
using AIStudio.AIOperations.PluginAudit;
using AIStudio.Chat;
using AIStudio.Dialogs;
using AIStudio.Dialogs.Settings;
using AIStudio.Settings;
using AIStudio.Tools.AssistantSessions;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.PluginSystem.Assistants;
using AIStudio.Tools.PluginSystem.Assistants.DataModel;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using Lua;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.WebUtilities;
using DialogOptions = AIStudio.Dialogs.DialogOptions;

namespace AIStudio.Assistants.Dynamic;

public partial class AssistantDynamic : AssistantBaseCore<NoSettingsPanel>
{
    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    [Inject]
    private DirectChatService DirectChatService { get; init; } = null!;

    [Inject]
    private PromptInjectionGuardService PromptInjectionGuard { get; init; } = null!;

    [Parameter] 
    public AssistantForm? RootComponent { get; set; }
    
    protected override string Title => this.title;
    protected override string Description => this.description;
    protected override ChatSystemPromptChoice ChatSystemPrompt => this.assistantPlugin?.ChatSystemPrompt ?? ChatSystemPromptChoice.AI_STUDIO_DEFAULT;
    protected override string SystemPrompt => this.systemPrompt;
    protected override bool AllowProfiles => this.allowProfiles;
    protected override bool ShowProfileSelection => this.showFooterProfileSelection;
    protected override string SubmitText => this.submitText;
    protected override Func<Task> SubmitAction => this.Submit;

    /// <remarks>
    /// A plugin that names its tools has decided for the user: its author wrote and tested the
    /// assistant with exactly these. Null keeps the footer selection for every other plugin.
    /// </remarks>
    protected override IReadOnlySet<string>? AssistantManagedToolIds => this.assistantToolIds;

    protected override bool SubmitDisabled => this.isSecurityBlocked;
    // Dynamic assistants do not have dedicated settings yet. Their internal identity keeps their
    // session and media state separate while ComponentsExtensions derives their defaults from chat.
    protected override Tools.Components Component => Tools.Components.DYNAMIC_ASSISTANT;

    /// <inheritdoc />
    /// <remarks>
    /// Empty for an assistant somebody built for themselves, see MayShareAssistantName.
    /// </remarks>
    protected override string RuntimeAssistantName => this.sharesAssistantName ? this.assistantPlugin?.Name ?? string.Empty : string.Empty;

    /// <summary>
    /// Gets the plugin ID as the assistant session instance ID.
    /// </summary>
    protected override string AssistantSessionInstanceId => this.assistantPlugin is null ? base.AssistantSessionInstanceId : this.assistantPlugin.Id.ToString();
    
    private string title = string.Empty;
    private string description = string.Empty;
    private string systemPrompt = string.Empty;
    private bool allowProfiles = true;
    private string submitText = string.Empty;
    private bool showFooterProfileSelection = true;
    private HashSet<string>? assistantToolIds;
    private PluginAssistants? assistantPlugin;
    
    private readonly AssistantState assistantState = new();
    private readonly Dictionary<string, string> imageCache = new();
    private readonly HashSet<string> executingButtonActions = [];
    private readonly HashSet<string> executingSwitchActions = [];
    private string pluginPath = string.Empty;
    private PluginAssistantAudit? audit;
    private string securityMessage = string.Empty;
    private bool isSecurityBlocked;
    private bool sharesAssistantName;
    private PluginAssistants? pendingChatLauncher;
    private const string ASSISTANT_QUERY_KEY = "assistantId";
    private static readonly Dictionary<string, object?> SPELLCHECK_ATTRIBUTES = new();
    private static readonly AssistantSessionStateKey<string> TITLE_STATE_KEY = new(nameof(title));
    private static readonly AssistantSessionStateKey<string> DESCRIPTION_STATE_KEY = new(nameof(description));
    private static readonly AssistantSessionStateKey<string> SYSTEM_PROMPT_STATE_KEY = new(nameof(systemPrompt));
    private static readonly AssistantSessionStateKey<bool> ALLOW_PROFILES_STATE_KEY = new(nameof(allowProfiles));
    private static readonly AssistantSessionStateKey<string> SUBMIT_TEXT_STATE_KEY = new(nameof(submitText));
    private static readonly AssistantSessionStateKey<bool> SHOW_FOOTER_PROFILE_SELECTION_STATE_KEY = new(nameof(showFooterProfileSelection));
    private static readonly AssistantSessionStateKey<HashSet<string>?> ASSISTANT_TOOL_IDS_STATE_KEY = new(nameof(assistantToolIds));
    private static readonly AssistantSessionStateKey<PluginAssistants?> ASSISTANT_PLUGIN_STATE_KEY = new(nameof(assistantPlugin));
    private static readonly AssistantSessionStateKey<AssistantState> ASSISTANT_STATE_STATE_KEY = new(nameof(assistantState));
    private static readonly AssistantSessionStateKey<Dictionary<string, string>> IMAGE_CACHE_STATE_KEY = new(nameof(imageCache), isDerived: true);
    private static readonly AssistantSessionStateKey<HashSet<string>> EXECUTING_BUTTON_ACTIONS_STATE_KEY = new(nameof(executingButtonActions), isKeptOutOfDrafts: true);
    private static readonly AssistantSessionStateKey<HashSet<string>> EXECUTING_SWITCH_ACTIONS_STATE_KEY = new(nameof(executingSwitchActions), isKeptOutOfDrafts: true);
    private static readonly AssistantSessionStateKey<string> PLUGIN_PATH_STATE_KEY = new(nameof(pluginPath));
    private static readonly AssistantSessionStateKey<PluginAssistantAudit?> AUDIT_STATE_KEY = new(nameof(audit));
    private static readonly AssistantSessionStateKey<string> SECURITY_MESSAGE_STATE_KEY = new(nameof(securityMessage));
    private static readonly AssistantSessionStateKey<bool> IS_SECURITY_BLOCKED_STATE_KEY = new(nameof(isSecurityBlocked));
    private static readonly AssistantSessionStateKey<bool> SHARES_ASSISTANT_NAME_STATE_KEY = new(nameof(sharesAssistantName));

    private bool CanReviseCurrentAssistant => this.assistantPlugin is { IsInternal: false, IsManagedByConfigServer: false } && !string.IsNullOrWhiteSpace(this.assistantPlugin.PluginPath);

    /// <inheritdoc />
    protected override void CaptureCustomAssistantSessionState(AssistantSessionStateWriter state)
    {
        state.Set(TITLE_STATE_KEY, this.title);
        state.Set(DESCRIPTION_STATE_KEY, this.description);
        state.Set(SYSTEM_PROMPT_STATE_KEY, this.systemPrompt);
        state.Set(ALLOW_PROFILES_STATE_KEY, this.allowProfiles);
        state.Set(SUBMIT_TEXT_STATE_KEY, this.submitText);
        state.Set(SHOW_FOOTER_PROFILE_SELECTION_STATE_KEY, this.showFooterProfileSelection);
        state.Set(ASSISTANT_TOOL_IDS_STATE_KEY, this.assistantToolIds);
        state.Set(ASSISTANT_PLUGIN_STATE_KEY, this.assistantPlugin);
        state.Set(ASSISTANT_STATE_STATE_KEY, this.assistantState.Clone());
        state.SetDictionary(IMAGE_CACHE_STATE_KEY, this.imageCache);
        state.SetHashSet(EXECUTING_BUTTON_ACTIONS_STATE_KEY, this.executingButtonActions);
        state.SetHashSet(EXECUTING_SWITCH_ACTIONS_STATE_KEY, this.executingSwitchActions);
        state.Set(PLUGIN_PATH_STATE_KEY, this.pluginPath);
        state.Set(AUDIT_STATE_KEY, this.audit);
        state.Set(SECURITY_MESSAGE_STATE_KEY, this.securityMessage);
        state.Set(IS_SECURITY_BLOCKED_STATE_KEY, this.isSecurityBlocked);
        state.Set(SHARES_ASSISTANT_NAME_STATE_KEY, this.sharesAssistantName);
    }

    /// <inheritdoc />
    protected override void RestoreCustomAssistantSessionState(AssistantSessionStateReader state)
    {
        if (state.IsDraft)
        {
            this.RestoreDraftState(state);
            return;
        }

        state.Restore(TITLE_STATE_KEY, value => this.title = value);
        state.Restore(DESCRIPTION_STATE_KEY, value => this.description = value);
        state.Restore(SYSTEM_PROMPT_STATE_KEY, value => this.systemPrompt = value);
        state.Restore(ALLOW_PROFILES_STATE_KEY, value => this.allowProfiles = value);
        state.Restore(SUBMIT_TEXT_STATE_KEY, value => this.submitText = value);
        state.Restore(SHOW_FOOTER_PROFILE_SELECTION_STATE_KEY, value => this.showFooterProfileSelection = value);
        state.Restore(ASSISTANT_TOOL_IDS_STATE_KEY, value => this.assistantToolIds = value);
        state.Restore(ASSISTANT_PLUGIN_STATE_KEY, value => this.assistantPlugin = value);
        state.Restore(ASSISTANT_STATE_STATE_KEY, value => this.assistantState.CopyFrom(value));
        state.RestoreDictionary(IMAGE_CACHE_STATE_KEY, this.imageCache);
        state.RestoreHashSet(EXECUTING_BUTTON_ACTIONS_STATE_KEY, this.executingButtonActions);
        state.RestoreHashSet(EXECUTING_SWITCH_ACTIONS_STATE_KEY, this.executingSwitchActions);
        state.Restore(PLUGIN_PATH_STATE_KEY, value => this.pluginPath = value);
        state.Restore(AUDIT_STATE_KEY, value => this.audit = value);
        state.Restore(SECURITY_MESSAGE_STATE_KEY, value => this.securityMessage = value);
        state.Restore(IS_SECURITY_BLOCKED_STATE_KEY, value => this.isSecurityBlocked = value);
        state.Restore(SHARES_ASSISTANT_NAME_STATE_KEY, value => this.sharesAssistantName = value);
    }

    /// <summary>
    /// Restores from a draft what the user entered into the form.
    /// </summary>
    /// <remarks>
    /// Everything else follows from the plugin as it is now, see OnInitialized: while the user was elsewhere,
    /// the plugin may have changed, or the organization may have withdrawn its approval. A draft therefore
    /// brings back neither the plugin, its audit, its security state, nor its system prompt, so that a
    /// blocked assistant stays blocked. What the user entered comes back only into the same version of a
    /// plugin which may start: the components of another version may differ, and a blocked assistant shows
    /// no form. Flags of work in progress inside the form, such as a running content cleaner, stay cleared.
    /// </remarks>
    /// <param name="draft">The reader of the draft.</param>
    private void RestoreDraftState(AssistantSessionStateReader draft)
    {
        if (this.isSecurityBlocked || this.assistantPlugin is not { } currentPlugin)
            return;

        PluginAssistants? pluginOfDraft = null;
        draft.Restore(ASSISTANT_PLUGIN_STATE_KEY, value => pluginOfDraft = value);
        if (pluginOfDraft is null || pluginOfDraft.Id != currentPlugin.Id)
            return;

        if (!ReferenceEquals(pluginOfDraft, currentPlugin) && !string.Equals(pluginOfDraft.ComputeAuditHash(), currentPlugin.ComputeAuditHash(), StringComparison.Ordinal))
            return;

        draft.Restore(ASSISTANT_STATE_STATE_KEY, value =>
        {
            this.assistantState.CopyFrom(value);
            this.assistantState.ClearFlagsOfWorkInProgress();
        });

        draft.RestoreDictionary(IMAGE_CACHE_STATE_KEY, this.imageCache);
    }

    #region Implementation of AssistantBase

    protected override void OnInitialized()
    {
        // Configure the spellchecking for the instance name input:
        this.SettingsManager.InjectSpellchecking(SPELLCHECK_ATTRIBUTES);
        
        var pluginAssistant = this.ResolveAssistantPlugin();
        if (pluginAssistant is null)
        {
            this.Logger.LogWarning("AssistantDynamic could not resolve a registered assistant plugin.");
            base.OnInitialized();
            return;
        }

        //
        // Direct chat launchers have no assistant form: the plugin loader does not read
        // SystemPrompt, SubmitText, AllowProfiles, or UI for them. Rendering this page for a
        // launcher would show an empty shell, so we remember it here and open its chat as soon
        // as we may run asynchronous work:
        //
        if (pluginAssistant.StartsChatDirectly)
        {
            this.assistantPlugin = pluginAssistant;
            this.title = pluginAssistant.AssistantTitle;
            this.description = pluginAssistant.AssistantDescription;
            this.pendingChatLauncher = pluginAssistant;
            base.OnInitialized();
            return;
        }

        this.assistantPlugin = pluginAssistant;
        this.RootComponent = pluginAssistant.RootComponent;
        this.title = pluginAssistant.AssistantTitle;
        this.description = pluginAssistant.AssistantDescription;
        this.systemPrompt = pluginAssistant.SystemPrompt;
        this.submitText = pluginAssistant.SubmitText;
        this.allowProfiles = pluginAssistant.AllowProfiles;
        this.assistantToolIds = this.ReadPluginToolIds(pluginAssistant);
        this.showFooterProfileSelection = !pluginAssistant.HasEmbeddedProfileSelection;
        this.pluginPath = pluginAssistant.PluginPath;
        var pluginHash = pluginAssistant.ComputeAuditHash();
        this.audit = this.SettingsManager.ConfigurationData.AssistantPluginAudits.FirstOrDefault(x => x.PluginId == pluginAssistant.Id && x.PluginHash == pluginHash);

        var securityState = PluginAssistantSecurityResolver.Resolve(this.SettingsManager, pluginAssistant);
        this.sharesAssistantName = MayShareAssistantName(pluginAssistant, securityState);
        if (!securityState.CanStartAssistant)
        {
            this.assistantPlugin = pluginAssistant;
            this.securityMessage = securityState.Description;
            this.isSecurityBlocked = true;
            base.OnInitialized();
            return;
        }
        
        var rootComponent = this.RootComponent;
        if (rootComponent is not null)
        {
            this.InitializeComponentState(rootComponent.Children);
        }

        base.OnInitialized();
    }

    protected override async Task OnInitializedAsync()
    {
        await base.OnInitializedAsync();

        if (this.pendingChatLauncher is not { } launcherPlugin)
            return;

        this.pendingChatLauncher = null;
        await this.OpenChatLauncherAsync(launcherPlugin);
    }

    protected override void ResetForm()
    {
        this.assistantState.Clear();

        var rootComponent = this.RootComponent;
        if (rootComponent is not null)
            this.InitializeComponentState(rootComponent.Children);
    }

    protected override bool MightPreselectValues()
    {
        // Dynamic assistants have arbitrary fields supplied via plugins, so there
        // isn't a built-in settings section to prefill values. Always return
        // false to keep the plugin-specified defaults.
        return false;
    }

    #endregion

    #region Implementation of dynamic plugin init

    private PluginAssistants? ResolveAssistantPlugin()
    {
        var pluginAssistants = PluginFactory.RunningPlugins.OfType<PluginAssistants>()
            .Where(plugin => this.SettingsManager.IsAssistantPluginAvailable(plugin))
            .ToList();
        if (pluginAssistants.Count == 0)
            return null;

        var requestedPluginId = this.TryGetAssistantIdFromQuery();
        if (requestedPluginId is not { } id)
            return FirstFormAssistant();

        var requestedPlugin = pluginAssistants.FirstOrDefault(p => p.Id == id);
        return requestedPlugin ?? FirstFormAssistant();

        //
        // Direct chat launchers have no form to render, so they must never serve as the fallback
        // for a missing or unknown assistant id. Only an explicitly requested launcher opens its
        // chat; everything else falls back to the first form assistant:
        //
        PluginAssistants? FirstFormAssistant() => pluginAssistants.FirstOrDefault(plugin => !plugin.StartsChatDirectly);
    }

    private Guid? TryGetAssistantIdFromQuery()
    {
        var uri = this.NavigationManager.ToAbsoluteUri(this.NavigationManager.Uri);
        if (string.IsNullOrWhiteSpace(uri.Query))
            return null;

        var query = QueryHelpers.ParseQuery(uri.Query);
        if (!query.TryGetValue(ASSISTANT_QUERY_KEY, out var values))
            return null;

        var value = values.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(value))
            return null;

        if (Guid.TryParse(value, out var assistantId))
            return assistantId;

        this.Logger.LogWarning("AssistantDynamic query parameter '{Parameter}' is not a valid GUID.", value);
        return null;
    }

    private async Task OpenRevisionDialogAsync()
    {
        if (this.assistantPlugin is null || !this.CanReviseCurrentAssistant)
            return;

        var testContext = await this.BuildRevisionTestContextAsync();
        var parameters = new DialogParameters<AssistantPluginRevisionDialog>
        {
            { x => x.PluginId, this.assistantPlugin.Id },
            { x => x.PluginLocalPath, this.assistantPlugin.PluginPath },
            { x => x.TestContext, testContext },
        };

        var dialog = await this.DialogService.ShowAsync<AssistantPluginRevisionDialog>(this.T("Revise Assistant"), parameters, DialogOptions.BLOCKING_FULLSCREEN);
        var result = await dialog.Result;
        if (result is null || result.Canceled)
            return;

        if (result.Data is not AssistantPluginRevisionDialogResult revisionResult)
            return;

        this.Logger.LogInformation($"AssistantDynamic of plugin '{revisionResult.PluginName}' ({revisionResult.PluginName}) was successfully revised with audit result {revisionResult.Audit?.Level ?? PluginAuditLevel.UNKNOWN}.");
        var updatedPlugin = PluginFactory.RunningPlugins.OfType<PluginAssistants>().FirstOrDefault(x => x.Id == revisionResult.PluginId);
        if (updatedPlugin is not null && !updatedPlugin.StartsChatDirectly)
            this.ApplyUpdatedAssistantPlugin(updatedPlugin);

        await this.MessageBus.SendSuccess(new(AppIcons.REVISE_ASSISTANT, string.Format(this.T("The assistant '{0}' has been updated."), revisionResult.PluginName)));
        await this.MessageBus.SendMessage<bool>(this, Event.PLUGINS_RELOADED);
        await this.MessageBus.SendMessage<bool>(this, Event.CONFIGURATION_CHANGED);

        if (updatedPlugin is { StartsChatDirectly: true })
        {
            await this.OpenChatLauncherAsync(updatedPlugin);
            return;
        }

        await this.InvokeAsync(this.StateHasChanged);
    }

    private async Task OpenChatLauncherAsync(PluginAssistants launcherPlugin)
    {
        var result = await this.DirectChatService.TryCreateAssistantChatAsync(launcherPlugin);
        if (result.Request is null)
        {
            await this.MessageBus.SendError(new(AppIcons.ERROR, result.ErrorMessage));
            this.NavigationManager.NavigateTo(Routes.ASSISTANTS);
            return;
        }

        MessageBus.INSTANCE.DeferMessage(this, Event.SEND_TO_CHAT, result.Request);
        this.NavigationManager.NavigateTo(Routes.CHAT);
    }

    private async Task<string> BuildRevisionTestContextAsync()
    {
        var builder = new StringBuilder();

        if (this.assistantPlugin is not null)
        {
            var componentSummary = this.assistantPlugin.CreateAuditComponentSummary();
            if (!string.IsNullOrWhiteSpace(componentSummary))
            {
                builder.AppendLineLF("Current component overview:");
                builder.AppendLineLF(componentSummary);
                builder.AppendLineLF();
            }
        }

        var promptPreview = await this.CollectUserPromptAsync();
        if (!string.IsNullOrWhiteSpace(promptPreview))
        {
            builder.AppendLineLF("Current prompt preview from the assistant form:");
            builder.AppendLineLF(promptPreview);
            builder.AppendLineLF();
        }

        if (this.ResultingContentBlock?.Content is ContentText text && !string.IsNullOrWhiteSpace(text.Text))
        {
            builder.AppendLineLF("Last assistant response visible in this session:");
            builder.AppendLineLF(text.Text);
        }

        return builder.ToString().Trim();
    }

    private void ApplyUpdatedAssistantPlugin(PluginAssistants updatedPlugin)
    {
        this.assistantPlugin = updatedPlugin;
        this.RootComponent = updatedPlugin.RootComponent;
        this.title = updatedPlugin.AssistantTitle;
        this.description = updatedPlugin.AssistantDescription;
        this.systemPrompt = updatedPlugin.SystemPrompt;
        this.submitText = updatedPlugin.SubmitText;
        this.allowProfiles = updatedPlugin.AllowProfiles;
        this.assistantToolIds = this.ReadPluginToolIds(updatedPlugin);
        this.showFooterProfileSelection = !updatedPlugin.HasEmbeddedProfileSelection;
        this.pluginPath = updatedPlugin.PluginPath;
        var pluginHash = updatedPlugin.ComputeAuditHash();
        this.audit = this.SettingsManager.ConfigurationData.AssistantPluginAudits.FirstOrDefault(x => x.PluginId == updatedPlugin.Id && x.PluginHash == pluginHash);

        var securityState = PluginAssistantSecurityResolver.Resolve(this.SettingsManager, updatedPlugin);
        this.securityMessage = securityState.CanStartAssistant ? string.Empty : securityState.Description;
        this.isSecurityBlocked = !securityState.CanStartAssistant;
        this.sharesAssistantName = MayShareAssistantName(updatedPlugin, securityState);

        this.assistantState.Clear();
        if (this.RootComponent is not null)
            this.InitializeComponentState(this.RootComponent.Children);
    }

    #endregion

    /// <summary>
    /// Whether requests may name this assistant plugin, e.g., in the User-Agent for self-hosted servers.
    /// </summary>
    /// <remarks>
    /// Only assistants from AI Studio itself or from the organization are named: those shipped with
    /// the app, rolled out by its configuration server, or approved by it. Everybody can build an
    /// assistant of their own with the Assistant Builder, and its name may well be personal, such as
    /// an application to one particular company. That name stays on the device; the request still
    /// names the component, so the operators can count it as an assistant all the same.
    /// </remarks>
    /// <param name="plugin">The assistant plugin.</param>
    /// <param name="securityState">Its security state, which tells whether the organization approved it.</param>
    /// <returns>True when its name may be shared; otherwise, false.</returns>
    private static bool MayShareAssistantName(PluginAssistants plugin, PluginAssistantSecurityState securityState) =>
        plugin.IsInternal || plugin.IsManagedByConfigServer || securityState.IsEnterpriseApproved;

    /// <summary>
    /// Reads the tools this plugin names for its assistant.
    /// </summary>
    /// <remarks>
    /// An ID this installation does not know stays in the set on purpose: the tool may arrive with
    /// a plugin installed later, and dropping it here would silently turn a plugin that names tools
    /// into one that lets the user choose.
    /// </remarks>
    private HashSet<string>? ReadPluginToolIds(PluginAssistants plugin) => plugin.AssistantToolIds is { } toolIds ? this.ToolRegistry.NormalizeSelection(toolIds) : null;

    private async Task<string> CollectUserPromptAsync()
    {
        var stateForPrompt = await this.assistantState.CloneForPromptAsync(this.PromptInjectionGuard);
        if (this.assistantPlugin?.HasCustomPromptBuilder != true) return this.CollectUserPromptFallback(stateForPrompt);
        
        var input = this.BuildPluginInput(stateForPrompt);
        var prompt = await this.assistantPlugin.TryBuildPromptAsync(input, this.CancellationTokenSource?.Token ?? CancellationToken.None);
        return !string.IsNullOrWhiteSpace(prompt) ? prompt : this.CollectUserPromptFallback(stateForPrompt);
    }

    /// <summary>
    /// Builds what a function of the plugin gets.
    /// </summary>
    /// <param name="formState">The state of the form. For a prompt, take the one of AssistantState.CloneForPromptAsync.</param>
    private LuaTable BuildPluginInput(AssistantState formState)
    {
        var rootComponent = this.RootComponent;
        var state = rootComponent is not null
            ? formState.ToLuaTable(rootComponent.Children)
            : new LuaTable();

        var profile = new LuaTable
        {
            ["Name"] = this.CurrentProfile.Name,
            ["NeedToKnow"] = this.CurrentProfile.NeedToKnow,
            ["Actions"] = this.CurrentProfile.Actions,
            ["Num"] = this.CurrentProfile.Num,
        };
        
        state["profile"] = profile;
        return state;
    }

    private string CollectUserPromptFallback(AssistantState stateForPrompt)
    {
        var prompt = string.Empty;
        var rootComponent = this.RootComponent;
        return rootComponent is null ? prompt : CollectUserPromptFallback(rootComponent.Children, stateForPrompt);
    }

    /// <summary>
    /// Whether this assistant has exactly one drop zone, which is what allows that zone to be the
    /// default target of the whole assistant.
    /// </summary>
    /// <remarks>
    /// With a single zone, a drop anywhere in the assistant can only mean that one, so the habitual
    /// "just drop it somewhere" keeps working. With several, it would be a guess: the first zone in
    /// the markup would take the files meant for its neighbour, which is the very defect that hit
    /// testing exists to remove. So no zone gets the role and every drop has to be aimed. A plugin
    /// cannot opt out of this, and it does not have to know about it either.
    /// The count is walked per render rather than cached: an assistant holds a few dozen components
    /// at most, and a stale count would be a defect nobody would look for.
    /// </remarks>
    private bool HasSingleDropZone => this.RootComponent is not null && CountDropZones(this.RootComponent.Children) is 1;

    /// <summary>
    /// Counts the components which accept a drop, including those nested inside layout components.
    /// </summary>
    /// <param name="components">The components to look through.</param>
    /// <returns>The number of drop zones.</returns>
    private static int CountDropZones(IEnumerable<IAssistantComponent> components)
    {
        var count = 0;
        foreach (var component in components)
        {
            if (component.Type is AssistantComponentType.FILE_CONTENT_READER or AssistantComponentType.FILE_ATTACHMENTS)
                count++;

            if (component.Children.Count > 0)
                count += CountDropZones(component.Children);
        }

        return count;
    }

    private void InitializeComponentState(IEnumerable<IAssistantComponent> components)
    {
        foreach (var component in components)
        {
            if (component is IStatefulAssistantComponent statefulComponent)
                statefulComponent.InitializeState(this.assistantState);

            if (component.Children.Count > 0)
                this.InitializeComponentState(component.Children);
        }
    }

    private static string MergeClass(string customClass, string fallback)
    {
        var trimmedCustom = customClass.Trim();
        var trimmedFallback = fallback.Trim();
        if (string.IsNullOrEmpty(trimmedCustom))
            return trimmedFallback;

        return string.IsNullOrEmpty(trimmedFallback) ? trimmedCustom : $"{trimmedCustom} {trimmedFallback}";
    }

    private static string GetOptionalStyle(string? style) => string.IsNullOrWhiteSpace(style) ? string.Empty : style;

    private List<FileAttachment> CollectFileAttachments() =>
        this.assistantState.FileAttachments.Values
            .SelectMany(static state => state.DocumentPaths)
            .ToList();

    private bool IsButtonActionRunning(string buttonName) => this.executingButtonActions.Contains(buttonName);
    private bool IsSwitchActionRunning(string switchName) => this.executingSwitchActions.Contains(switchName);

    private async Task ExecuteButtonActionAsync(AssistantButton button)
    {
        if (this.assistantPlugin is null || button.Action is null || string.IsNullOrWhiteSpace(button.Name))
            return;

        if (!this.executingButtonActions.Add(button.Name))
            return;

        try
        {
            var input = this.BuildPluginInput(this.assistantState);
            var cancellationToken = this.CancellationTokenSource?.Token ?? CancellationToken.None;
            var result = await this.assistantPlugin.TryInvokeButtonActionAsync(button, input, cancellationToken);
            if (result is not null)
                this.ApplyActionResult(result, AssistantComponentType.BUTTON);
        }
        finally
        {
            this.executingButtonActions.Remove(button.Name);
            await this.InvokeAsync(this.StateHasChanged);
        }
    }

    private async Task ExecuteSwitchChangedAsync(AssistantSwitch switchComponent, bool value)
    {
        if (string.IsNullOrWhiteSpace(switchComponent.Name))
            return;

        this.assistantState.Booleans[switchComponent.Name] = value;

        if (this.assistantPlugin is null || switchComponent.OnChanged is null)
        {
            await this.InvokeAsync(this.StateHasChanged);
            return;
        }

        if (!this.executingSwitchActions.Add(switchComponent.Name))
            return;

        try
        {
            var input = this.BuildPluginInput(this.assistantState);
            var cancellationToken = this.CancellationTokenSource?.Token ?? CancellationToken.None;
            var result = await this.assistantPlugin.TryInvokeSwitchChangedAsync(switchComponent, input, cancellationToken);
            if (result is not null)
                this.ApplyActionResult(result, AssistantComponentType.SWITCH);
        }
        finally
        {
            this.executingSwitchActions.Remove(switchComponent.Name);
            await this.InvokeAsync(this.StateHasChanged);
        }
    }

    private void ApplyActionResult(LuaTable result, AssistantComponentType sourceType)
    {
        if (!result.TryGetValue("state", out var statesValue))
            return;

        if (!statesValue.TryRead<LuaTable>(out var stateTable))
        {
            this.Logger.LogWarning($"Assistant {sourceType} callback returned a non-table 'state' value. The result is ignored.");
            return;
        }

        foreach (var component in stateTable)
        {
            if (!component.Key.TryRead<string>(out var componentName) || string.IsNullOrWhiteSpace(componentName))
                continue;

            if (!component.Value.TryRead<LuaTable>(out var componentUpdate))
            {
                this.Logger.LogWarning($"Assistant {sourceType} callback returned a non-table update for '{componentName}'. The result is ignored.");
                continue;
            }

            this.TryApplyComponentUpdate(componentName, componentUpdate, sourceType);
        }
    }

    private void TryApplyComponentUpdate(string componentName, LuaTable componentUpdate, AssistantComponentType sourceType)
    {
        if (componentUpdate.TryGetValue("Value", out var value))
            this.TryApplyFieldUpdate(componentName, value, sourceType);

        if (!componentUpdate.TryGetValue("Props", out var propsValue))
            return;

        if (!propsValue.TryRead<LuaTable>(out var propsTable))
        {
            this.Logger.LogWarning($"Assistant {sourceType} callback returned a non-table 'Props' value for '{componentName}'. The props update is ignored.");
            return;
        }

        var rootComponent = this.RootComponent;
        if (rootComponent is null || !TryFindNamedComponent(rootComponent.Children, componentName, out var component))
        {
            this.Logger.LogWarning($"Assistant {sourceType} callback tried to update props of unknown component '{componentName}'. The props update is ignored.");
            return;
        }

        this.ApplyPropUpdates(component, propsTable, sourceType);
    }

    private void TryApplyFieldUpdate(string fieldName, LuaValue value, AssistantComponentType sourceType)
    {
        if (this.assistantState.TryApplyValue(fieldName, value, out var expectedType))
            return;

        if (!string.IsNullOrWhiteSpace(expectedType))
        {
            this.Logger.LogWarning($"Assistant {sourceType} callback tried to write an invalid value to '{fieldName}'. Expected {expectedType}.");
            return;
        }

        this.Logger.LogWarning($"Assistant {sourceType} callback tried to update unknown field '{fieldName}'. The value is ignored.");
    }

    private void ApplyPropUpdates(IAssistantComponent component, LuaTable propsTable, AssistantComponentType sourceType)
    {
        var propSpec = ComponentPropSpecs.SPECS.GetValueOrDefault(component.Type);

        foreach (var prop in propsTable)
        {
            if (!prop.Key.TryRead<string>(out var propName) || string.IsNullOrWhiteSpace(propName))
                continue;

            // A plugin may still use a former name of a prop. The current name wins when the update holds both:
            if (propSpec is not null)
            {
                if (!propSpec.TryGetCurrentName(propName, propsTable, out var currentName))
                    continue;

                propName = currentName;
            }

            if (propSpec is not null && propSpec.NonWriteable.Contains(propName, StringComparer.Ordinal))
            {
                this.Logger.LogWarning($"Assistant {sourceType} callback tried to update non-writeable prop '{propName}' on component '{GetComponentName(component)}'. The value is ignored.");
                continue;
            }

            if (!AssistantLuaConversion.TryReadScalarOrStructuredValue(prop.Value, out var convertedValue))
            {
                this.Logger.LogWarning($"Assistant {sourceType} callback returned an unsupported value for prop '{propName}' on component '{GetComponentName(component)}'. The props update is ignored.");
                continue;
            }

            component.Props[propName] = convertedValue;
        }
    }

    private static bool TryFindNamedComponent(IEnumerable<IAssistantComponent> components, string componentName, out IAssistantComponent component)
    {
        foreach (var candidate in components)
        {
            if (candidate is INamedAssistantComponent named && string.Equals(named.Name, componentName, StringComparison.Ordinal))
            {
                component = candidate;
                return true;
            }

            if (candidate.Children.Count > 0 && TryFindNamedComponent(candidate.Children, componentName, out component))
                return true;
        }

        component = null!;
        return false;
    }

    private static string GetComponentName(IAssistantComponent component) => component is INamedAssistantComponent named ? named.Name : component.Type.ToString();

    private EventCallback<HashSet<string>> CreateMultiselectDropdownChangedCallback(string fieldName) =>
        EventCallback.Factory.Create<HashSet<string>>(this, values =>
        {
            this.assistantState.MultiSelect[fieldName] = values;
        });

    private string? ValidateProfileSelection(AssistantProfileSelection profileSelection, Profile? profile)
    {
        if (profile != null && profile != Profile.NO_PROFILE) return null;
        return !string.IsNullOrWhiteSpace(profileSelection.ValidationMessage) ? profileSelection.ValidationMessage : this.TA("Please select one of your profiles.");
    }
    
    private async Task Submit()
    {
        if (this.assistantPlugin is not null)
        {
            var securityState = PluginAssistantSecurityResolver.Resolve(this.SettingsManager, this.assistantPlugin);
            if (!securityState.CanStartAssistant)
                return;
        }

        this.CreateChatThread();

        // The plugin alone knows what its task needs of an image, and its prompt says so:
        var prompt = await this.CollectUserPromptAsync();
        var time = this.AddUserRequest(prompt, hideContentFromUser: false, imageQuestion: prompt, this.CollectFileAttachments());
        await this.AddAIResponseAsync(time);
    }

    private static string CollectUserPromptFallback(IEnumerable<IAssistantComponent> components, AssistantState stateForPrompt)
    {
        var prompt = new StringBuilder();

        foreach (var component in components)
        {
            if (component is IStatefulAssistantComponent statefulComponent)
                prompt.Append(statefulComponent.UserPromptFallback(stateForPrompt));

            if (component.Children.Count > 0)
            {
                prompt.Append(CollectUserPromptFallback(component.Children, stateForPrompt));
            }
        }
        
        return prompt.AppendLineLF().ToString();
    }
}
