using System.Text;

using AIStudio.Dialogs;
using AIStudio.Provider;
using AIStudio.Dialogs.Settings;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components.Settings;

public partial class SettingsPanelTools : SettingsPanelBase
{
    [Inject]
    private ToolRegistry ToolRegistry { get; init; } = null!;

    private IReadOnlyList<ToolCatalogItem> items = [];

    protected override async Task OnInitializedAsync()
    {
        this.ApplyFilters([], [ Event.CONFIGURATION_CHANGED ]);
        this.items = await this.ToolRegistry.GetCatalogAsync(this.ToolRegistry.GetAllDefinitions());
        await base.OnInitializedAsync();
    }

    private async Task OpenSettings(ToolCatalogItem item)
    {
        var parameters = new DialogParameters<ToolSettingsDialog>
        {
            { x => x.CollectionId, item.Id },
        };

        var dialog = await this.DialogService.ShowAsync<ToolSettingsDialog>(null, parameters, Dialogs.DialogOptions.FULLSCREEN);
        await dialog.Result;
        this.items = await this.ToolRegistry.GetCatalogAsync(this.ToolRegistry.GetAllDefinitions());
        this.StateHasChanged();
    }

    private async Task OpenExport(ToolCatalogItem item)
    {
        if (!this.SettingsManager.ConfigurationData.App.ShowAdminSettings)
            return;

        var parameters = new DialogParameters<ToolSettingsExportDialog>
        {
            { x => x.CollectionId, item.Id },
        };

        await this.DialogService.ShowAsync<ToolSettingsExportDialog>(null, parameters, Dialogs.DialogOptions.FULLSCREEN);
    }

    /// <summary>
    /// Asks the user before they switch off allowances for the rest of a chat or for an assistant; switching them on needs no confirmation.
    /// </summary>
    /// <remarks>
    /// Without allowances, assistants which work in the background cannot use the tools which require confirmation,
    /// and some of them do not start at all. Nothing else tells the user so before they open one of these assistants,
    /// so the question names each of them the user can see, see ToolRunConsentAssistants.
    /// </remarks>
    /// <param name="updatedState">The state the user chose.</param>
    /// <returns>True when the option may take the state.</returns>
    private async Task<bool> ConfirmAllowApprovingToolsForWholeChatChange(bool updatedState)
    {
        if (updatedState)
            return true;

        var assistants = ToolRunConsentAssistants.ALL
            .Where(assistant => this.SettingsManager.IsAssistantVisible(assistant.Component, withLogging: false, requiredPreviewFeature: assistant.Component.RequiredPreviewFeature))
            .ToList();

        if (assistants.Count is 0)
            return true;

        var body = new StringBuilder();
        body.AppendLineLF(this.TA("Assistants which work in the background cannot show a tool call for confirmation. Once you confirm every call individually, they no longer use the tools which require your confirmation:"));
        body.AppendLineLF();
        foreach (var assistant in assistants)
        {
            var consequence = assistant.MayRunWithoutTools ? this.T("works without these tools") : this.T("cannot start, because it needs these tools");
            body.AppendLineLF($"- {Markdown.EscapeInlineText(assistant.Component.Name)}: {Markdown.EscapeInlineText(consequence)}");
        }

        body.AppendLineLF();
        var toolNames = this.items.Where(item => item is { IsActive: true, MayRequireApproval: true }).Select(item => Markdown.EscapeInlineText(item.DisplayName)).ToList();
        body.AppendLineLF(toolNames.Count is 0
            ? this.TA("Right now, no tool requires your confirmation, so this matters only once one does.")
            : string.Format(this.TA("These tools require your confirmation right now: {0}."), string.Join(", ", toolNames)));

        body.AppendLineLF();
        body.AppendLineLF(this.TA("Do you want to confirm every tool call individually from now on?"));

        var dialogParameters = new DialogParameters<ConfirmDialog> { { x => x.MarkdownBody, body.ToString() } };
        var dialogReference = await this.DialogService.ShowAsync<ConfirmDialog>(this.T("Confirm Every Tool Call Individually"), dialogParameters, Dialogs.DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        return dialogResult is { Canceled: false };
    }

    private static bool IsSwitchedOffByUser(ToolCatalogItem item) => item.SwitchOffReason is ToolOfferBlockReason.TOOL_SWITCHED_OFF_BY_USER;

    /// <summary>
    /// Whether the user cannot switch this tool on or off, because their organization switched it or all tools off.
    /// </summary>
    private static bool IsSwitchLocked(ToolCatalogItem item) => item.SwitchOffReason is ToolOfferBlockReason.TOOLS_SWITCHED_OFF or ToolOfferBlockReason.TOOL_SWITCHED_OFF;

    private string GetSwitchTooltip(ToolCatalogItem item)
    {
        if (IsSwitchLocked(item))
            return this.TA("This tool has been disabled by your organization.");

        return IsSwitchedOffByUser(item)
            ? this.TA("Switch this tool on to use it again.")
            : this.TA("Switch this tool off if you never need it. It then appears in no tool selection, and the AI cannot use it.");
    }

    private async Task SwitchToolOnOrOff(ToolCatalogItem item, bool isOn)
    {
        if (IsSwitchLocked(item))
            return;

        this.ToolRegistry.SetSwitchedOffByUser(item.Id, !isOn);
        await this.SettingsManager.StoreSettings();
        this.items = await this.ToolRegistry.GetCatalogAsync(this.ToolRegistry.GetAllDefinitions());

        // Tool selections which are open right now load their list anew:
        await this.MessageBus.SendMessage<bool>(this, Event.CONFIGURATION_CHANGED);
    }

    /// <remarks>
    /// Points to the settings of the tool only where the user can change something there: not for a tool which asks
    /// whatever the settings say, nor for one whose need the organization fixed, nor while every call is asked for.
    /// </remarks>
    private string GetApprovalTooltip(ToolCatalogItem item) =>
        item is { AsksInEveryMode: false, ApprovalNeed.IsLocked: false } && this.SettingsManager.ConfigurationData.Tools.ToolApprovalMode is ToolApprovalMode.ASK_FOR_TOOLS_REQUIRING_APPROVAL
            ? this.TA("You confirm the calls of this tool before they run. You can change this in its settings.")
            : this.TA("You confirm the calls of this tool before they run.");

    private string GetConfigurationTooltip(ToolCatalogItem item) => item.ConfigurationState.MissingRequiredFields.Count switch
    {
        _ when !string.IsNullOrWhiteSpace(item.ConfigurationState.Message) => item.ConfigurationState.Message,
        0 => this.T("This tool still needs to be configured."),
        _ => string.Format(this.T("Missing required settings: {0}"), string.Join(", ", item.ConfigurationState.MissingRequiredFields.Select(fieldName => this.GetFieldDisplayName(item, fieldName))))
    };

    /// <remarks>
    /// The missing fields are those of the first tool whose settings are incomplete, see
    /// ToolCatalogItem.ConfigurationState, so that tool names them.
    /// </remarks>
    private string GetFieldDisplayName(ToolCatalogItem item, string fieldName)
    {
        var tool = item.Tools.FirstOrDefault(tool => !tool.ConfigurationState.IsConfigured);
        var fieldDefinition = tool?.Definition.SettingsSchema.Properties.GetValueOrDefault(fieldName);
        if (tool is null || fieldDefinition is null)
            return fieldName;

        return tool.Implementation.GetSettingsFieldLabel(fieldName, fieldDefinition);
    }

    //
    // Every provider has at least UNTRUSTED, so that minimum would keep out no provider, just as no minimum,
    // while it reads as if it kept out the untrusted ones. Where each source sets its own level, the first
    // entry of the menu restores that, and a level at or below the default of the tool would change nothing
    // but the label, so only stricter ones are offered:
    //
    private static IEnumerable<ConfidenceLevel> GetSelectableConfidenceLevels(ToolCatalogItem item) =>
        Enum.GetValues<ConfidenceLevel>().OrderBy(x => x).Where(x => x is not (ConfidenceLevel.UNKNOWN or ConfidenceLevel.UNTRUSTED) && (item.PerSourceConfidence is null || x > item.DefaultMinimumProviderConfidence));

    private string GetCurrentConfidenceLevelName(ToolCatalogItem item) => item is { IsConfidenceSetPerSource: true, PerSourceConfidence: { } perSourceConfidence }
        ? perSourceConfidence.Name
        : this.GetConfidenceLevelName(GetMinimumProviderConfidence(item));

    // Short, because it labels the button in a narrow column whose heading already names the
    // minimum confidence; the long wording wraps into a tall block there:
    private string GetConfidenceLevelName(ConfidenceLevel confidenceLevel) => confidenceLevel is ConfidenceLevel.NONE
        ? this.T("No minimum")
        : confidenceLevel.Name;

    // Without a level of its own, the button keeps the color of every other button, rather than that of a level which says nothing here:
    private string SetCurrentConfidenceLevelColorStyle(ToolCatalogItem item) => item.IsConfidenceSetPerSource
        ? string.Empty
        : $"background-color: {GetMinimumProviderConfidence(item).GetBackgroundColor(this.SettingsManager)};";

    private bool IsConfidenceMenuLocked(ToolCatalogItem item) => item.ConfidenceTakenOverFrom is not null
        || ManagedConfiguration.TryGet(x => x.Tools, x => x.MinimumProviderConfidenceByToolId, out var meta) && meta.IsLocked;

    private string? GetConfidenceTooltip(ToolCatalogItem item)
    {
        if (item.ConfidenceTakenOverFrom is { } otherName)
            return string.Format(this.T("This tool always takes over the level of '{0}'."), otherName);

        return item.IsConfidenceSetPerSource ? item.PerSourceConfidence?.Explanation : null;
    }

    // The catalog already carries the resolved level, so there is nothing to look up again:
    private static ConfidenceLevel GetMinimumProviderConfidence(ToolCatalogItem item) => item.MinimumProviderConfidence;

    private async Task ChangeMinimumProviderConfidence(ToolCatalogItem item, ConfidenceLevel confidenceLevel)
    {
        this.ToolRegistry.SetMinimumProviderConfidence(item.Id, confidenceLevel);
        await this.SettingsManager.StoreSettings();
        this.items = await this.ToolRegistry.GetCatalogAsync(this.ToolRegistry.GetAllDefinitions());
        await this.MessageBus.SendMessage<bool>(this, Event.CONFIGURATION_CHANGED);
    }

    protected override async Task ProcessIncomingMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data) where T : default
    {
        switch (triggeredEvent)
        {
            case Event.CONFIGURATION_CHANGED:
                this.items = await this.ToolRegistry.GetCatalogAsync(this.ToolRegistry.GetAllDefinitions());
                await this.InvokeAsync(this.StateHasChanged);
                break;
        }
    }
}
