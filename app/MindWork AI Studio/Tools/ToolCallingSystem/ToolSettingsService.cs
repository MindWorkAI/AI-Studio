using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Services;

namespace AIStudio.Tools.ToolCallingSystem;

public sealed partial class ToolSettingsService(SettingsManager settingsManager, RustService rustService, ILogger<ToolSettingsService> logger)
{
    /// <summary>
    /// The ID under which the settings of a tool are kept: its settings owner, or its own ID when it names none.
    /// </summary>
    /// <remarks>
    /// The one place which answers this. Reading, saving, the keyring, the keys an organization
    /// uses, the export, and the restore all ask here, so tools which share an owner share every
    /// one of their settings, and a tool without an owner keeps them where they always were:
    /// "DataTools.Settings[toolId]" and "tool::toolId::fieldName" in the keyring.
    /// </remarks>
    public static string GetSettingsOwnerId(ToolDefinition definition) => string.IsNullOrWhiteSpace(definition.SettingsOwnerId) ? definition.Id : definition.SettingsOwnerId;

    /// <summary>
    /// Whether a settings owner consists of 1 to 64 ASCII letters, digits, underscores, or hyphens.
    /// </summary>
    /// <remarks>
    /// Every key of a setting joins the owner and the field name: "ownerId.fieldName" for an
    /// organization, "tool::ownerId::fieldName" in the keyring. A field name may hold dots of its
    /// own, so an owner with a dot or a colon could build the key of a field of another owner: the
    /// owner "web_search.tavily" with the field "apiKey" would read "web_search.tavily.apiKey", the
    /// API key an organization locked for the field "tavily.apiKey" of the tool "web_search".
    /// Without dots and colons, the first separator of a key always ends its owner.<br/><br/>
    /// The characters are those of a function name, see ToolExecutor.IsValidFunctionName, which
    /// every tool of the app meets with its ID. The reason is another one, though, so each rule
    /// keeps its own code: should one of them change, the other must not change along.
    /// </remarks>
    public static bool IsValidSettingsOwnerId(string ownerId) =>
        ownerId.Length is > 0 and <= 64 &&
        ownerId.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-');

    /// <summary>
    /// Builds the key under which an organization's configuration addresses one tool setting.
    /// </summary>
    /// <remarks>
    /// The key is never split again, so a field name may hold dots of its own, such as
    /// "tavily.apiKey" or "hr_db.password".
    /// </remarks>
    private static string ManagedSettingKey(string ownerId, string fieldName) => $"{ownerId}.{fieldName}";

    /// <summary>
    /// The settings owner of tools whose settings are read or saved together.
    /// </summary>
    /// <remarks>
    /// Throws an ArgumentException when the tools name different settings owners.
    /// </remarks>
    /// <param name="definitions">The tools, at least one.</param>
    /// <returns>The settings owner all of them share.</returns>
    private static string GetSharedSettingsOwnerId(IReadOnlyList<ToolDefinition> definitions)
    {
        var ownerId = GetSettingsOwnerId(definitions[0]);
        if (definitions.Any(definition => GetSettingsOwnerId(definition) != ownerId))
            throw new ArgumentException("All tools whose settings are read or saved together must share one settings owner.", nameof(definitions));

        return ownerId;
    }

    /// <summary>
    /// Reads the effective settings of one tool.
    /// </summary>
    /// <remarks>
    /// The settings are read under the settings owner of the tool, see GetSettingsOwnerId, but only
    /// the fields the tool declares itself: another tool of the same owner may know more. See the
    /// overload for several tools.
    /// </remarks>
    /// <param name="definition">The tool.</param>
    /// <returns>The values of its fields, by field name; a field without a value is left out.</returns>
    public Task<Dictionary<string, string>> GetSettingsAsync(ToolDefinition definition) => this.GetSettingsAsync([definition]);

    /// <summary>
    /// Reads the effective settings of tools which share one settings owner, once for all of them.
    /// </summary>
    /// <remarks>
    /// Every field any of the tools declares is read once, the field of the first tool declaring it
    /// deciding whether it is a secret, as in SaveSettingsAsync. So a secret which several tools
    /// declare is read from the keyring once, and a password manager asks the user once.<br/><br/>
    /// Three sources, in this order: a value an organization locked wins over everything, then
    /// the value the user saved, then a default an organization pre-filled.<br/><br/>
    /// A secret knows only two of them. It comes from the operating system's keyring, where what
    /// the user typed lives, or — locked — from the organization's configuration, encrypted with
    /// the enterprise secret. There is deliberately no pre-filled default for a secret: a
    /// pre-filled value is one the user may save as their own, which would copy the
    /// organization's key into their keyring, where removing the configuration plugin could no
    /// longer take it back.
    /// </remarks>
    /// <param name="definitions">The tools, all with the same settings owner, see GetSettingsOwnerId.</param>
    /// <returns>The values of their fields, by field name; a field without a value is left out.</returns>
    public async Task<Dictionary<string, string>> GetSettingsAsync(IReadOnlyList<ToolDefinition> definitions)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (definitions.Count is 0)
            return values;

        var ownerId = GetSharedSettingsOwnerId(definitions);
        var storedValues = settingsManager.ConfigurationData.Tools.Settings.GetValueOrDefault(ownerId);
        var lockedSettings = settingsManager.ConfigurationData.Tools.LockedToolSettings;
        var defaultSettings = settingsManager.ConfigurationData.Tools.DefaultToolSettings;

        var readFieldNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in definitions.SelectMany(definition => definition.SettingsSchema.Properties))
        {
            var fieldName = property.Key;
            var fieldDefinition = property.Value;
            if (!readFieldNames.Add(fieldName))
                continue;

            var managedKey = ManagedSettingKey(ownerId, fieldName);
            if (fieldDefinition.Secret)
            {
                //
                // A locked secret belongs to the organization, and the user's own is then not
                // even read: whoever fixed this field decided which key is used, and reaching
                // for another one would undo that decision. The keyring keeps what the user
                // typed, untouched, which is what hands it back when the plugin is gone.
                //
                if (lockedSettings.TryGetValue(managedKey, out var lockedSecret))
                {
                    if (this.TryDecryptManagedSecret(managedKey, lockedSecret, out var managedSecret))
                        values[fieldName] = managedSecret;

                    continue;
                }

                var response = await rustService.GetSecret(new ToolSettingsSecretId(ownerId, fieldName), SecretStoreType.TOOL_SETTINGS, isTrying: true);
                if (response.Success)
                    values[fieldName] = await response.Secret.Decrypt(Program.ENCRYPTION);

                continue;
            }

            if (lockedSettings.TryGetValue(managedKey, out var lockedValue))
                values[fieldName] = lockedValue;
            else if (storedValues?.TryGetValue(fieldName, out var storedValue) is true)
                values[fieldName] = storedValue;
            else if (defaultSettings.TryGetValue(managedKey, out var defaultValue))
                values[fieldName] = defaultValue;
        }

        return values;
    }

    public async Task<ToolConfigurationState> GetConfigurationStateAsync(
        ToolDefinition definition,
        IToolImplementation? implementation = null,
        CancellationToken token = default)
    {
        var values = await this.GetSettingsAsync(definition);
        return await this.ValidateSettingsAsync(definition, values, implementation, token);
    }

    public async Task<ToolConfigurationState> ValidateSettingsAsync(
        ToolDefinition definition,
        IReadOnlyDictionary<string, string> values,
        IToolImplementation? implementation = null,
        CancellationToken token = default)
    {
        var missing = new List<string>();
        foreach (var requiredField in definition.SettingsSchema.Required)
        {
            if (!values.TryGetValue(requiredField, out var value) || string.IsNullOrWhiteSpace(value))
                missing.Add(requiredField);
        }

        if (missing.Count > 0)
        {
            return new ToolConfigurationState
            {
                IsConfigured = false,
                MissingRequiredFields = missing,
            };
        }

        //
        // A broken list of excluded files and folders stops the tool rather than letting it run
        // without some of the exclusions, and so does a list of folders, or a single folder, with an
        // entry which names no folder by its full path. The dialog never saves one, but a
        // configuration plugin may provide one. A list the tool hides right now takes no effect, and
        // the user could not correct it, see IToolImplementation.IsSettingsFieldVisible:
        //
        foreach (var (fieldName, fieldDefinition) in definition.SettingsSchema.Properties)
        {
            if ((!fieldDefinition.IsFileExclusionList && !fieldDefinition.IsFolderList && !fieldDefinition.IsFolder) || !values.TryGetValue(fieldName, out var list))
                continue;

            if (implementation is not null && !implementation.IsSettingsFieldVisible(fieldName, values))
                continue;

            var label = implementation?.GetSettingsFieldLabel(fieldName, fieldDefinition);
            if (DescribeListIssue(fieldDefinition, list, string.IsNullOrWhiteSpace(label) ? fieldName : label) is not { } message)
                continue;

            return new ToolConfigurationState
            {
                IsConfigured = false,
                Message = message,
            };
        }

        if (implementation is not null)
        {
            var validationState = await implementation.ValidateConfigurationAsync(definition, values, token);
            if (validationState is not null && !validationState.IsConfigured)
                return validationState;
        }

        return new ToolConfigurationState
        {
            IsConfigured = true,
        };
    }

    /// <summary>
    /// Says what is wrong with a list of excluded files and folders, with a list of folders, or with a single folder.
    /// </summary>
    /// <param name="fieldDefinition">The field which holds the list or the folder.</param>
    /// <param name="list">The list, or the folder.</param>
    /// <param name="label">What the user knows the field by.</param>
    /// <returns>The message, or null when the value is valid.</returns>
    private static string? DescribeListIssue(ToolSettingsFieldDefinition fieldDefinition, string list, string label)
    {
        if (fieldDefinition.IsFileExclusionList && FileExclusions.Validate(list) is { } exclusionIssue)
            return string.Format(TB("The setting '{0}' is no valid list of excluded files and folders. {1}"), label, exclusionIssue);

        if (fieldDefinition.IsFolderList && FolderList.Validate(list) is { } folderIssue)
            return string.Format(TB("The setting '{0}' is no valid list of folders. {1}"), label, folderIssue);

        if (fieldDefinition.IsFolder && FolderList.ValidateSingle(list) is { } singleFolderIssue)
            return string.Format(TB("The setting '{0}' names no valid folder. {1}"), label, singleFolderIssue);

        return null;
    }

    /// <summary>
    /// Fills in the default of every list of excluded files and folders, and of every list of folders,
    /// which was never set.
    /// </summary>
    /// <remarks>
    /// The settings dialog shows the list a tool works with, so that the user edits that list
    /// rather than an empty one which stands for the default, see
    /// ToolSettingsFieldDefinition.IsFileExclusionList and IsFolderList. Saving the dialog then
    /// stores the default as the user's own list. A list which was set, even empty, stays as it is.
    /// As in SaveSettingsAsync, the first tool declaring a field decides about it.
    /// </remarks>
    /// <param name="tools">The tools whose fields to fill in, all with the same settings owner.</param>
    /// <param name="values">The values as GetSettingsAsync read them, by field name; filled in place.</param>
    public static void AddDefaultLists(IEnumerable<ToolCatalogTool> tools, Dictionary<string, string> values)
    {
        var fieldNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tool in tools)
        {
            foreach (var (fieldName, fieldDefinition) in tool.Definition.SettingsSchema.Properties)
            {
                if (!fieldNames.Add(fieldName) || (!fieldDefinition.IsFileExclusionList && !fieldDefinition.IsFolderList) || values.ContainsKey(fieldName))
                    continue;

                values[fieldName] = tool.Implementation.GetSettingsFieldDefaultValue(fieldName, fieldDefinition) ?? string.Empty;
            }
        }
    }

    public Task<ToolSettingsSaveResult> SaveSettingsAsync(ToolDefinition definition, IReadOnlyDictionary<string, string> values) => this.SaveSettingsAsync([definition], values);

    /// <summary>
    /// Saves the settings of tools which share one settings owner, once for all of them.
    /// </summary>
    /// <remarks>
    /// Every field any of the tools declares is written, the field of the first tool declaring it
    /// deciding whether it is a secret, as in the settings dialog. A field nobody sent a value for is
    /// written empty, except a secret: that one stays in the keyring as it is, since the dialog sends
    /// only the secrets the user changed, see LeaveOutUnchangedSecrets. An empty secret which was
    /// sent is removed from the keyring.<br/><br/>
    /// A secret the keyring refuses stops nothing: every other field is saved all the same, and the
    /// first refusal is reported. A keyring which refuses one secret refuses the others for the same
    /// reason, as a rule, such as a locked collection.<br/><br/>
    /// A field which follows its default is removed instead of written. An empty value would not do: the user set it, so it
    /// wins over the preset of an organization, see GetSettingsAsync.
    /// </remarks>
    /// <param name="definitions">The tools, all with the same settings owner, see GetSettingsOwnerId.</param>
    /// <param name="values">The values of their fields, by field name.</param>
    /// <param name="fieldsFollowingDefault">The names of the fields, no secrets among them, which follow their default; null for none.</param>
    /// <returns>NONE when everything was saved, otherwise the first secret the keyring refused.</returns>
    public async Task<ToolSettingsSaveResult> SaveSettingsAsync(IReadOnlyList<ToolDefinition> definitions, IReadOnlyDictionary<string, string> values, IReadOnlySet<string>? fieldsFollowingDefault = null)
    {
        if (definitions.Count is 0)
            return ToolSettingsSaveResult.NONE;

        var ownerId = GetSharedSettingsOwnerId(definitions);
        if (!settingsManager.ConfigurationData.Tools.Settings.TryGetValue(ownerId, out var storedValues))
        {
            storedValues = new Dictionary<string, string>(StringComparer.Ordinal);
            settingsManager.ConfigurationData.Tools.Settings[ownerId] = storedValues;
        }

        var result = ToolSettingsSaveResult.NONE;
        var savedFieldNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var definition in definitions)
        {
            foreach (var property in definition.SettingsSchema.Properties)
            {
                var fieldName = property.Key;
                var fieldDefinition = property.Value;
                if (!savedFieldNames.Add(fieldName))
                    continue;

                var isSent = values.TryGetValue(fieldName, out var value);
                value ??= string.Empty;

                // A locked setting belongs to the organization; whatever the dialog sent for it is
                // discarded rather than stored where it would never be read again:
                if (this.IsFieldLocked(definition, fieldName))
                    continue;

                if (fieldDefinition.Secret)
                {
                    // A secret which was not sent may be one the keyring could not read; removing it would lose it:
                    if (!isSent)
                        continue;

                    var secretId = new ToolSettingsSecretId(ownerId, fieldName);
                    var issue = await this.WriteSecretAsync(secretId, value);
                    if (issue is not null && result.IsSaved)
                        result = new(fieldName, issue);

                    continue;
                }

                if (fieldsFollowingDefault?.Contains(fieldName) is true)
                    storedValues.Remove(fieldName);
                else
                    storedValues[fieldName] = value;
            }
        }

        await settingsManager.StoreSettings();
        await MessageBus.INSTANCE.SendMessage<object?>(null, Event.CONFIGURATION_CHANGED);
        return result;
    }

    /// <summary>
    /// The values to save, without the secrets the user left as they were loaded.
    /// </summary>
    /// <remarks>
    /// A secret the keyring could not read when the settings were loaded, e.g., because the user
    /// dismissed the prompt of a password manager, arrives as an empty field, just like a secret
    /// nobody ever stored. Saving that empty field would remove the secret the keyring still holds.
    /// Therefore, only a secret whose value differs from the loaded one is kept, a value which was
    /// not loaded counting as empty:<br/>
    /// - a secret the user did not touch stays in the keyring as it is, whether it was read or not;<br/>
    /// - a secret the user cleared after it was read is removed;<br/>
    /// - a secret the user typed is stored.<br/><br/>
    /// Leaving out a secret which did not change also spares the user a prompt of the password
    /// manager for it. Every other field is kept. As in SaveSettingsAsync, the field of the first
    /// tool declaring it decides whether it is a secret.
    /// </remarks>
    /// <param name="definitions">The tools the values belong to, all with the same settings owner.</param>
    /// <param name="values">The values as the user left them, by field name.</param>
    /// <param name="loadedValues">The values as they were loaded, see GetSettingsAsync.</param>
    /// <returns>The values to pass to SaveSettingsAsync.</returns>
    public static Dictionary<string, string> LeaveOutUnchangedSecrets(IEnumerable<ToolDefinition> definitions, IReadOnlyDictionary<string, string> values, IReadOnlyDictionary<string, string> loadedValues)
    {
        var fieldNames = new HashSet<string>(StringComparer.Ordinal);
        var unchangedSecrets = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (fieldName, fieldDefinition) in definitions.SelectMany(definition => definition.SettingsSchema.Properties))
        {
            if (!fieldNames.Add(fieldName) || !fieldDefinition.Secret)
                continue;

            if (values.GetValueOrDefault(fieldName, string.Empty) == loadedValues.GetValueOrDefault(fieldName, string.Empty))
                unchangedSecrets.Add(fieldName);
        }

        return values.Where(value => !unchangedSecrets.Contains(value.Key)).ToDictionary(StringComparer.Ordinal);
    }

    /// <summary>
    /// Stores a secret in the keyring, or removes it when it is empty.
    /// </summary>
    /// <remarks>
    /// Removing a secret the keyring does not hold counts as done, so clearing a field which was
    /// never filled reports nothing.
    /// </remarks>
    /// <returns>Null when the keyring did as asked, otherwise why it refused, translated for the user.</returns>
    private async Task<string?> WriteSecretAsync(ToolSettingsSecretId secretId, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            var deleteResponse = await rustService.DeleteSecret(secretId, SecretStoreType.TOOL_SETTINGS);
            return deleteResponse.Success ? null : deleteResponse.Issue ?? string.Empty;
        }

        var storeResponse = await rustService.SetSecret(secretId, value, SecretStoreType.TOOL_SETTINGS);
        return storeResponse.Success ? null : storeResponse.Issue ?? string.Empty;
    }

    /// <summary>
    /// Whether an organization fixed this setting, which makes it read-only for the user.
    /// </summary>
    public bool IsFieldLocked(ToolDefinition definition, string fieldName) =>
        settingsManager.ConfigurationData.Tools.LockedToolSettings.ContainsKey(ManagedSettingKey(GetSettingsOwnerId(definition), fieldName));

    /// <summary>
    /// Finds the value an organization suggests for a setting, which applies until the user chooses one.
    /// </summary>
    /// <returns>The value, or null when the organization suggests none. An empty one suggests nothing.</returns>
    public string? FindOrganizationDefault(ToolDefinition definition, string fieldName) =>
        settingsManager.ConfigurationData.Tools.DefaultToolSettings.TryGetValue(ManagedSettingKey(GetSettingsOwnerId(definition), fieldName), out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;

    /// <summary>
    /// Finds what the last test of a service showed, see IToolBackendHost.
    /// </summary>
    /// <param name="definition">A tool which asks the service.</param>
    /// <param name="groupKey">The group which holds the settings of the service.</param>
    /// <returns>The last test which the user kept, or null when there is none.</returns>
    public DataToolBackendTest? FindLastTest(ToolDefinition definition, string groupKey) => settingsManager.ConfigurationData.Tools.ScholarlyBackendTests.GetValueOrDefault(ManagedSettingKey(GetSettingsOwnerId(definition), groupKey));

    /// <summary>
    /// Keeps what a test of a service showed, in place of the test before. Saving the settings of the tool stores it.
    /// </summary>
    /// <param name="definition">A tool which asks the service.</param>
    /// <param name="groupKey">The group which holds the settings of the service.</param>
    /// <param name="test">What the test showed.</param>
    public void SetLastTest(ToolDefinition definition, string groupKey, DataToolBackendTest test) => settingsManager.ConfigurationData.Tools.ScholarlyBackendTests[ManagedSettingKey(GetSettingsOwnerId(definition), groupKey)] = test;

    /// <summary>
    /// Decrypts a secret an organization deployed through a configuration plugin.
    /// </summary>
    /// <remarks>
    /// The value arrives encrypted with the enterprise secret and is decrypted here, on the way
    /// to the tool, rather than copied into the keyring. A configuration file holding ciphertext
    /// is worth nothing without that secret, which lives outside every file AI Studio deploys —
    /// in the registry or an environment variable.<br/><br/>
    /// Only the encrypted form is accepted: a plaintext secret in a configuration file would be
    /// readable by everyone the file reaches, so it is refused rather than used. That is the same
    /// rule the LLM providers and the data sources follow for their keys.<br/><br/>
    /// A secret that cannot be decrypted leaves the field empty, which makes the tool count as
    /// unconfigured and say so. The alternative — searching with somebody else's key — would be
    /// worse than not searching.
    /// </remarks>
    private bool TryDecryptManagedSecret(string managedKey, string? encryptedSecret, out string secret)
    {
        secret = string.Empty;
        if (string.IsNullOrWhiteSpace(encryptedSecret))
            return false;

        if (!EnterpriseEncryption.IsEncrypted(encryptedSecret))
        {
            logger.LogWarning("The managed tool setting '{ManagedKey}' holds a plaintext secret. Only encrypted secrets, starting with 'ENC:', are supported.", managedKey);
            return false;
        }

        var encryption = PluginFactory.EnterpriseEncryption;
        if (encryption?.IsAvailable is not true)
        {
            logger.LogWarning("The managed tool setting '{ManagedKey}' holds an encrypted secret, but no enterprise encryption secret is configured.", managedKey);
            return false;
        }

        if (!encryption.TryDecrypt(encryptedSecret, out var decryptedSecret))
        {
            logger.LogWarning("Failed to decrypt the managed tool setting '{ManagedKey}'. The enterprise encryption secret may be the wrong one.", managedKey);
            return false;
        }

        secret = decryptedSecret;
        return true;
    }
}