using AIStudio.Dialogs;
using AIStudio.Tools.PluginSystem.ToolPlugins;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// The security card and the switch of a tool plugin on the plugin page.
/// </summary>
/// <remarks>
/// What the switch shows and does is up to ToolPluginSwitch, and whether a plugin works is up to
/// ToolPluginTrustService: this component decides nothing on its own.
/// </remarks>
public partial class ToolPluginActivation : MSGComponentBase
{
    /// <summary>
    /// The ID of the plugin.
    /// </summary>
    [Parameter, EditorRequired]
    public Guid PluginId { get; set; }

    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    [Inject]
    private ToolPluginTrustService TrustService { get; init; } = null!;

    [Inject]
    private ToolPluginTextFilter TextFilter { get; init; } = null!;

    /// <summary>
    /// The key of the switch in the page. A new key puts a new switch into its place.
    /// </summary>
    private int switchKey;

    /// <summary>
    /// What the switch shows, asked again whenever the plugins or the settings change.
    /// </summary>
    private ToolPluginSwitch activationSwitch = null!;

    #region Overrides of MSGComponentBase

    protected override async Task OnInitializedAsync()
    {
        this.ApplyFilters([], [ Event.CONFIGURATION_CHANGED ]);
        await base.OnInitializedAsync();
    }

    protected override void OnParametersSet()
    {
        this.activationSwitch = ToolPluginSwitch.Of(this.PluginId, this.TrustService);
        base.OnParametersSet();
    }

    protected override async Task ProcessIncomingMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data) where T : default
    {
        // MSGComponentBase renders the component for PLUGINS_RELOADED, which comes here afterward:
        if (triggeredEvent is not (Event.CONFIGURATION_CHANGED or Event.PLUGINS_RELOADED))
            return;

        this.activationSwitch = ToolPluginSwitch.Of(this.PluginId, this.TrustService);
        await this.InvokeAsync(this.StateHasChanged);
    }

    #endregion

    private async Task SwitchAsync()
    {
        try
        {
            await this.SwitchCoreAsync();
        }
        finally
        {
            this.activationSwitch = ToolPluginSwitch.Of(this.PluginId, this.TrustService);
        }
    }

    private async Task SwitchCoreAsync()
    {
        // Asked again, since the plugin may be another one than when the switch was rendered:
        var activationSwitch = ToolPluginSwitch.Of(this.PluginId, this.TrustService);
        if (activationSwitch is { IsLocked: false, IsOn: true })
        {
            await this.TrustService.DisableAsync(this.PluginId);
            return;
        }

        //
        // The switch moved with the click, and MudBlazor does not move it back while its value stays the
        // same. The new switch shows what is true: the plugin stays off until the user agreed to it.
        //
        this.switchKey++;
        if (activationSwitch is { IsLocked: true } or { Plugin: null })
            return;

        //
        // When enabling fails, e.g., because the plugin changed meanwhile, the dialog shows the plugin as
        // it is now, and says why it cannot be enabled:
        //
        if (activationSwitch.ShowsPluginFirst || !await this.TrustService.EnableAsync(this.PluginId, activationSwitch.Plugin.Snapshot.Hash))
            await ToolPluginConsentDialog.ShowAsync(this.DialogService, this.TrustService, this.TextFilter, this.PluginId);
    }
}