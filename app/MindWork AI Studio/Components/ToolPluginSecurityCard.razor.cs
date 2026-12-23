using AIStudio.Dialogs;
using AIStudio.Tools.PluginSystem.ToolPlugins;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows on the plugin page whether a tool plugin may be used, who vouches for it, and what is wrong with it.
/// </summary>
/// <remarks>
/// The counterpart of AssistantPluginSecurityCard. The card sums up; the dialog behind its button shows
/// everything the plugin does, and takes the consent.
/// </remarks>
public partial class ToolPluginSecurityCard : MSGComponentBase
{
    /// <summary>
    /// The running plugin.
    /// </summary>
    [Parameter, EditorRequired]
    public PluginTools Plugin { get; set; } = null!;

    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    [Inject]
    private ToolPluginTrustService TrustService { get; init; } = null!;

    [Inject]
    private ToolPluginTextFilter TextFilter { get; init; } = null!;

    private bool showSecurityCard;
    private bool showMetadata;

    /// <summary>
    /// The texts of the plugin after the filter went over them, or null while they were not checked yet.
    /// </summary>
    /// <remarks>
    /// Never the texts of the manifest: the user reads only what the filter saw, see ToolPluginTextFilter.
    /// </remarks>
    private ToolPluginFilteredTexts? Texts => this.TextFilter.TryGet(this.Plugin, out var texts) ? texts : null;

    #region Overrides of MSGComponentBase

    protected override async Task OnInitializedAsync()
    {
        this.ApplyFilters([], [ Event.CONFIGURATION_CHANGED ]);
        await base.OnInitializedAsync();
    }

    protected override async Task ProcessIncomingMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data) where T : default
    {
        // PLUGINS_RELOADED renders the component in MSGComponentBase already:
        if (triggeredEvent is Event.CONFIGURATION_CHANGED)
            await this.InvokeAsync(this.StateHasChanged);
    }

    #endregion

    private void ToggleSecurityCard() => this.showSecurityCard = !this.showSecurityCard;

    private void HideSecurityCard() => this.showSecurityCard = false;

    private void ToggleMetadata() => this.showMetadata = !this.showMetadata;

    private async Task OpenDialogAsync()
    {
        // The popover would lie on top of the dialog:
        this.showSecurityCard = false;
        await ToolPluginConsentDialog.ShowAsync(this.DialogService, this.TrustService, this.TextFilter, this.Plugin.Id);
    }

    private string GetCollectionLabel(ToolPluginCollection collection) => collection.ToolKeys.Count is 1
        ? string.Format(this.T("{0} (1 tool)"), collection.Name)
        : string.Format(this.T("{0} ({1} tools)"), collection.Name, collection.ToolKeys.Count);
}