using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem.ToolPlugins;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Lists the collections of a tool plugin with their tools: what each tool does to data, where it sends data, and who may get what it returns.
/// </summary>
public partial class ToolPluginCollectionList : MSGComponentBase
{
    /// <summary>
    /// The manifest of the plugin, with the texts the prompt injection filter went over.
    /// </summary>
    [Parameter, EditorRequired]
    public ToolPluginManifest Manifest { get; set; } = ToolPluginManifest.NONE;

    [Inject]
    private ToolPluginCapabilities Capabilities { get; init; } = null!;

    private IEnumerable<ToolPluginTool> GetTools(ToolPluginCollection collection) => this.Manifest.Tools.Where(tool => string.Equals(tool.CollectionKey, collection.Key, StringComparison.Ordinal));

    private ToolOutboundData GetOutboundData(ToolPluginTool tool) => this.Capabilities.GetOutboundData(this.Manifest.GetUsedPermissions(tool));

    private string GetConfidenceText(ToolPluginCollection collection) => collection.MinimumConfidence is { } minimumConfidence and not ConfidenceLevel.NONE
        ? string.Format(this.T("Providers need at least this confidence level: {0}"), minimumConfidence.Name)
        : this.T("The plugin asks for no minimum confidence level of the provider");

    private string GetDataSecurityText(ToolPluginCollection collection) => collection.DataSecurity is DataSourceSecurity.SELF_HOSTED
        ? this.TA("Only self-hosted providers, or providers your organization trusts, may get what the tools return")
        : this.T("Cloud providers may get what the tools return as well");
}