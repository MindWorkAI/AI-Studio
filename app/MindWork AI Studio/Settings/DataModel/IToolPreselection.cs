namespace AIStudio.Settings.DataModel;

/// <summary>
/// The settings of a component which preselects tools whenever it starts, such as the chat or an assistant.
/// </summary>
/// <remarks>
/// The user chooses these tools in the settings of the component, and a configuration plugin presets or locks
/// them there like any other setting. ComponentsExtensions.GetToolSelection finds these settings for a component.
/// </remarks>
public interface IToolPreselection
{
    /// <summary>
    /// The tool collections preselected whenever the component starts, see DataTools.DisabledToolIds for the IDs.
    /// </summary>
    /// <remarks>
    /// Whatever of them cannot run, e.g., because the provider lacks the confidence a tool needs, is left out
    /// when a message is sent.
    /// </remarks>
    public HashSet<string> PreselectedToolIds { get; set; }
}