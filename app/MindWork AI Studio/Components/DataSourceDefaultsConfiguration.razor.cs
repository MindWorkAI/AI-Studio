using AIStudio.Settings.DataModel;
using AIStudio.Tools.RAG;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Lets the user choose the data sources and options an assistant starts with, in the settings of the assistant.
/// </summary>
/// <remarks>
/// Shows the options as SettingsManager.GetAssistantDataSourceOptions resolves them and stores a change as the user's
/// own choice. Options a configuration plugin locked stay read-only. Nothing shows while the assistant offers no data
/// sources, see SettingsManager.IsDataSourceSelectionVisible.
/// </remarks>
public partial class DataSourceDefaultsConfiguration : MSGComponentBase
{
    /// <summary>
    /// The assistant whose data sources are configured.
    /// </summary>
    [Parameter]
    public AIStudio.Tools.Components Component { get; set; } = AIStudio.Tools.Components.NONE;

    /// <summary>
    /// Whether the assistant lets an AI select the data sources and validate what they gave, see DataSourceSelection.AllowsAutomaticSelection.
    /// </summary>
    [Parameter]
    public bool AllowsAutomaticSelection { get; set; } = true;

    /// <summary>
    /// Whether the assistant shows a data source selection of its own, in which the user may change these options for a run.
    /// </summary>
    /// <remarks>
    /// An assistant without one, e.g., the BeyondFacts Lab, uses the options as they are set here.
    /// </remarks>
    [Parameter]
    public bool HasOwnSelection { get; set; } = true;

    private DataSourceOptions options = new();
    private AssistantDataSourcePresetSet presets = AssistantDataSourcePresetSet.NONE;

    protected override void OnInitialized()
    {
        this.presets = AssistantDataSourcePresets.Get(this.Component);
        this.options = this.SettingsManager.GetAssistantDataSourceOptions(this.Component);
        base.OnInitialized();
    }

    private Task OptionsChanged(DataSourceOptions updatedOptions)
    {
        this.SettingsManager.SetAssistantDataSourceOptions(this.Component, updatedOptions);
        return Task.CompletedTask;
    }
}