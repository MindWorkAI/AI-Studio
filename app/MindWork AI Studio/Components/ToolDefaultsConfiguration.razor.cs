using AIStudio.Settings;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// The tool selection of a component in its settings: whether it shows, and which tools it preselects.
/// </summary>
/// <remarks>
/// Reads and writes the settings which ComponentsExtensions.GetToolSelection names for the component. Whether a
/// configuration plugin locked them comes from the settings dialog, as for every other option there.
/// </remarks>
public partial class ToolDefaultsConfiguration : MSGComponentBase
{
    [Parameter]
    public AIStudio.Tools.Components Component { get; set; } = AIStudio.Tools.Components.CHAT;

    /// <summary>
    /// Is whether the tool selection shows locked by a configuration plugin?
    /// </summary>
    [Parameter]
    public Func<bool> IsVisibilityLocked { get; set; } = () => false;

    /// <summary>
    /// Are the preselected tools locked by a configuration plugin?
    /// </summary>
    [Parameter]
    public Func<bool> AreToolsLocked { get; set; } = () => false;

    [Inject]
    private ToolRegistry ToolRegistry { get; init; } = null!;

    private List<ConfigurationSelectData<string>> availableTools = [];

    private ToolSelectionSettings ToolSelection => this.Component.GetToolSelection(this.SettingsManager.ConfigurationData);

    // Only a selection which the user may hide comes with a switch for it:
    private bool HasVisibilitySwitch => this.ToolSelection.Placement is ToolSelectionPlacement.OPTIONAL;

    private string OptionTitle => this.Component is AIStudio.Tools.Components.CHAT ? this.T("Default tools for chat") : this.T("Default tools for this assistant");

    private string OptionHelp => this.Component is AIStudio.Tools.Components.CHAT
        ? this.TA("Choose which tools should be preselected for new chats.")
        : this.TA("Choose which tools should be preselected for new runs of this assistant.");

    /// <summary>
    /// Whether preselecting tools is pointless right now.
    /// </summary>
    /// <remarks>
    /// Only where the switch above decides whether the user ever sees a tool selection: a hidden
    /// selection makes its defaults meaningless. Without that switch, the selection always shows, or
    /// the assistant reaches its tools some other way — from a form field of its own, for instance —
    /// and the defaults do apply.
    /// </remarks>
    private bool AreDefaultToolsDisabled => this.ToolSelection is { Placement: ToolSelectionPlacement.OPTIONAL, IsVisible: false };

    private bool IsToolDisabled(string toolId) => !this.ToolRegistry.IsToolActive(toolId);

    protected override async Task OnInitializedAsync()
    {
        this.availableTools = (await this.ToolRegistry.GetCatalogAsync(this.Component))
            .Select(x => new ConfigurationSelectData<string>(x.DisplayName, x.Id))
            .ToList();
        await base.OnInitializedAsync();
    }

    private void UpdateVisibility(bool isVisible)
    {
        if (this.ToolSelection.Visibility is { } visibility)
            visibility.ShowToolSelection = isVisible;
    }

    // The list holds no tool the user switched off, so it must not count one as selected either:
    private HashSet<string> GetSelectedValues() => this.ToolRegistry.LeaveOutSwitchedOffByUser(this.ToolRegistry.GetDefaultToolIds(this.Component));

    // Tools the user switched off stay preselected, so switching them on again brings them back:
    private void UpdateSelection(HashSet<string> values)
    {
        if (this.ToolSelection.Preselection is { } preselection)
            preselection.PreselectedToolIds = this.ToolRegistry.KeepSwitchedOffByUser(preselection.PreselectedToolIds, values);
    }
}
