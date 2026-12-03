using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.RAG;

/// <summary>
/// Decides which data source options an assistant starts with, and whether it shows its data source selection.
/// </summary>
/// <remarks>
/// The sources count per option, in this order: a locked preset of the organization, the user's own choice, an
/// editable preset of the organization, and the factory default. A locked option stays locked whatever the user chose
/// for the others, so an organization can fix the data sources of an assistant and still let the user decide whether
/// an AI validates what they gave.<br/><br/>
/// The factory default takes whether data sources are switched on from AssistantDataSourceFactoryDefaults, and every
/// other option from the data source defaults of the chat: an organization or a user who preselected data sources for
/// new chats finds them preselected in the assistants which switch data sources on as well.
/// </remarks>
public static class AssistantDataSourceDefaults
{
    /// <summary>
    /// The data source options an assistant starts with.
    /// </summary>
    /// <param name="component">The assistant.</param>
    /// <param name="presets">What a configuration plugin presets for it, see AssistantDataSourcePresets.</param>
    /// <param name="ownChoice">The user's own choice, or null when the user chose nothing.</param>
    /// <param name="chatDefaults">The data source defaults of new chats, see DataChat.PreselectedDataSourceOptions.</param>
    /// <returns>New options, which the caller may change; switched off for an assistant without data sources.</returns>
    public static DataSourceOptions Resolve(Components component, AssistantDataSourcePresetSet presets, DataSourceOptions? ownChoice, DataSourceOptions chatDefaults)
    {
        var factoryDefault = AssistantDataSourceFactoryDefaults.Get(component);
        if (factoryDefault is AssistantDataSourceFactoryDefault.NOT_SUPPORTED)
            return new() { DisableDataSources = true };

        var hasOwnChoice = ownChoice is not null;
        return new()
        {
            DisableDataSources = Pick(presets.Disabled, hasOwnChoice, ownChoice?.DisableDataSources ?? true, factoryDefault is not AssistantDataSourceFactoryDefault.ON),
            AutomaticDataSourceSelection = Pick(presets.AutomaticSelection, hasOwnChoice, ownChoice?.AutomaticDataSourceSelection ?? false, chatDefaults.AutomaticDataSourceSelection),
            AutomaticValidation = Pick(presets.AutomaticValidation, hasOwnChoice, ownChoice?.AutomaticValidation ?? false, chatDefaults.AutomaticValidation),
            RetrievalMode = Pick(presets.RetrievalMode, hasOwnChoice, ownChoice?.RetrievalMode ?? DataSourceRetrievalMode.SEMANTIC_SEARCH, chatDefaults.RetrievalMode),
            PreselectedDataSourceIds = [..Pick(presets.DataSourceIds, hasOwnChoice, ownChoice?.PreselectedDataSourceIds ?? [], chatDefaults.PreselectedDataSourceIds)],
        };
    }

    /// <summary>
    /// Gives the options of a run the values the organization locked.
    /// </summary>
    /// <remarks>
    /// An assistant starts with the locked values, see Resolve, and its selection does not let the user change them.
    /// Options which came back from a draft or a run, though, may hold what was chosen before the organization locked
    /// them, so the locks are applied again whenever a thread gets its options.
    /// </remarks>
    /// <param name="options">The options of the run.</param>
    /// <param name="presets">What a configuration plugin presets for the assistant, see AssistantDataSourcePresets.</param>
    /// <returns>A copy of the options with the locked values.</returns>
    public static DataSourceOptions WithLockedValues(DataSourceOptions options, AssistantDataSourcePresetSet presets) => new()
    {
        DisableDataSources = presets.Disabled.IsLocked ? presets.Disabled.Value : options.DisableDataSources,
        AutomaticDataSourceSelection = presets.AutomaticSelection.IsLocked ? presets.AutomaticSelection.Value : options.AutomaticDataSourceSelection,
        AutomaticValidation = presets.AutomaticValidation.IsLocked ? presets.AutomaticValidation.Value : options.AutomaticValidation,
        RetrievalMode = presets.RetrievalMode.IsLocked ? presets.RetrievalMode.Value : options.RetrievalMode,
        PreselectedDataSourceIds = presets.DataSourceIds.IsLocked ? [..presets.DataSourceIds.Value] : [..options.PreselectedDataSourceIds],
    };

    /// <summary>
    /// Whether an assistant shows its data source selection.
    /// </summary>
    /// <remarks>
    /// Whether data sources are switched on is the user's to decide, but whether the assistant offers them at all is
    /// the organization's: a preset of ShowDataSourceSelection counts with or without AllowUserOverride. The preview
    /// of the data sources has to be switched on as well, which the caller checks.
    /// </remarks>
    /// <param name="component">The assistant.</param>
    /// <param name="presets">What a configuration plugin presets for it, see AssistantDataSourcePresets.</param>
    /// <returns>True when the assistant shows its data source selection.</returns>
    public static bool IsSelectionVisible(Components component, AssistantDataSourcePresetSet presets)
    {
        if (!AssistantDataSourceFactoryDefaults.IsSupported(component))
            return false;

        return !presets.ShowSelection.IsManaged || presets.ShowSelection.Value;
    }

    private static T Pick<T>(AssistantDataSourcePreset<T> preset, bool hasOwnChoice, T ownChoice, T factoryDefault)
    {
        if (preset.IsLocked)
            return preset.Value;

        if (hasOwnChoice)
            return ownChoice;

        return preset.IsEditableDefault ? preset.Value : factoryDefault;
    }
}