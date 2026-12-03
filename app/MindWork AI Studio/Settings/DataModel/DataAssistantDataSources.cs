namespace AIStudio.Settings.DataModel;

/// <summary>
/// Stores the user's own data source choices for the assistants.
/// </summary>
/// <remarks>
/// Kept apart from what a configuration plugin presets, see IAssistantDataSourceSettings, so that removing the plugin
/// hands the user's choice back unchanged, and from the factory default, so that a later version which ships another
/// default never overrides it. SettingsManager.GetAssistantDataSourceOptions decides between all of them.
/// </remarks>
public sealed class DataAssistantDataSources
{
    /// <summary>
    /// The data source options the user chose per component, keyed by the name of the component. A component missing
    /// here has no choice of the user, and so has an option which is null in its choice.
    /// </summary>
    public Dictionary<string, AssistantDataSourceChoice> ChoicesByComponent { get; set; } = [];
}