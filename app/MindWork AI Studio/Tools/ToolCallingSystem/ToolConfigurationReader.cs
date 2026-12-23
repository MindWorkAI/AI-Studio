namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Tells for several tools whether their settings are complete, and reads each setting only once.
/// </summary>
/// <remarks>
/// Tools which share a settings owner declare the same fields, see ToolSettingsService.GetSettingsOwnerId.
/// A plugin with ten tools and one password would otherwise read that password from the keyring ten
/// times whenever a list of tools is built, and a password manager may ask the user each time.<br/><br/>
/// Make one reader for one question, such as one catalog or one request, and drop it afterward: it
/// never notices that a setting changed. Not made for calls at the same time.
/// </remarks>
/// <param name="toolSettingsService">Reads and checks the settings.</param>
internal sealed class ToolConfigurationReader(ToolSettingsService toolSettingsService)
{
    private readonly Dictionary<string, OwnerSettings> settingsByOwnerId = new(StringComparer.Ordinal);

    /// <summary>
    /// What was read for one settings owner so far.
    /// </summary>
    private sealed class OwnerSettings
    {
        /// <summary>
        /// The fields which were read, whether they have a value or not.
        /// </summary>
        public HashSet<string> ReadFieldNames { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>
    /// Whether the settings of a tool are complete and valid.
    /// </summary>
    /// <remarks>
    /// A field two tools of an owner declare is read as the first of them declares it, as in
    /// ToolSettingsService.GetSettingsAsync. A tool is checked with the fields it declares itself.
    /// </remarks>
    /// <param name="definition">The tool.</param>
    /// <param name="implementation">Its implementation, which may check more than the required fields.</param>
    public async Task<ToolConfigurationState> GetStateAsync(ToolDefinition definition, IToolImplementation implementation)
    {
        var ownerId = ToolSettingsService.GetSettingsOwnerId(definition);
        if (!this.settingsByOwnerId.TryGetValue(ownerId, out var ownerSettings))
        {
            ownerSettings = new OwnerSettings();
            this.settingsByOwnerId[ownerId] = ownerSettings;
        }

        var fields = definition.SettingsSchema.Properties;
        var unreadFields = fields.Where(field => ownerSettings.ReadFieldNames.Add(field.Key)).ToDictionary(StringComparer.Ordinal);
        if (unreadFields.Count > 0)
        {
            foreach (var (fieldName, value) in await toolSettingsService.GetSettingsAsync(definition with { SettingsSchema = new ToolSettingsSchema { Properties = unreadFields } }))
                ownerSettings.Values[fieldName] = value;
        }

        var values = ownerSettings.Values.Where(value => fields.ContainsKey(value.Key)).ToDictionary(StringComparer.Ordinal);
        return await toolSettingsService.ValidateSettingsAsync(definition, values, implementation);
    }
}