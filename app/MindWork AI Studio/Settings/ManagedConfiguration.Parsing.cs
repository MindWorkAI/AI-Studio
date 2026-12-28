using System.Globalization;
using System.Linq.Expressions;

using AIStudio.Settings.DataModel;

using Lua;

namespace AIStudio.Settings;

public static partial class ManagedConfiguration
{
    /// <summary>
    /// Attempts to process the configuration settings from a Lua table for enum types.
    /// </summary>
    /// <remarks>
    /// When the configuration is successfully processed, it updates the configuration metadata with the configured value.
    /// Furthermore, it locks the managed state of the configuration metadata to the provided configuration plugin ID.
    /// The setting's value is set to the configured value.<br/><br/>
    ///
    /// A value which this version of AI Studio does not know counts as the one which UnknownSettingsValues has for the
    /// enum, the strictest one when the setting protects data. Without one, the plugin does not set anything.
    /// </remarks>
    /// <param name="configPluginId">The ID of the related configuration plugin.</param>
    /// <param name="settings">The Lua table containing the settings to process.</param>
    /// <param name="configSelection">The expression to select the configuration class.</param>
    /// <param name="propertyExpression">The expression to select the property within the configuration class.</param>
    /// <param name="dryRun">When true, the method will not apply any changes, but only check if the configuration can be read.</param>
    /// <param name="_">An unused parameter to help with type inference for enum types. You might ignore it when calling the method.</param>
    /// <param name="validator">An optional validator for rejecting enum values the setting does not support, e.g., a format a feature cannot write.</param>
    /// <typeparam name="TClass">The type of the configuration class.</typeparam>
    /// <typeparam name="TValue">The type of the property within the configuration class.</typeparam>
    /// <returns>True when the configuration was successfully processed, otherwise false.</returns>
    public static bool TryProcessConfiguration<TClass, TValue>(
        Expression<Func<Data, TClass>> configSelection,
        Expression<Func<TClass, TValue>> propertyExpression,
        Guid configPluginId,
        LuaTable settings,
        bool dryRun,
        TValue? _ = default,
        Func<TValue, bool>? validator = null)
        where TValue : Enum
    {
        //
        // Handle configured enum values
        //

        // Check if that configuration was registered:
        if(!TryGet(configSelection, propertyExpression, out var configMeta))
            return false;

        var successful = false;
        var configuredValue = configMeta.Default;

        // Step 1 -- try to read the Lua value out of the Lua table:
        if(settings.TryGetValue(SettingsManager.ToSettingName(propertyExpression), out var configuredEnumValue))
        {
            // Step 2 -- try to read the Lua value as a string, and step 3 -- try to parse it as the enum type:
            if(configuredEnumValue.TryRead<string>(out var configuredEnumText)
               && EnumNames.TryParse(typeof(TValue), configuredEnumText, out var configuredEnum)
               && (validator?.Invoke((TValue)configuredEnum) ?? true))
            {
                configuredValue = (TValue)configuredEnum;
                successful = true;
            }

            //
            // The organization wanted to set something, but mistyped it, or wrote it for a newer version.
            // When the setting protects data, leaving it to the user would be looser than anything the
            // organization can have meant. A dry run comes before the actual one, so only the actual one
            // reports the value:
            //
            else if (UnknownSettingsValues.TryGet(typeof(TValue), out var valueWhenUnknown))
            {
                configuredValue = (TValue)valueWhenUnknown;
                successful = true;

                if (!dryRun)
                    Log.LogWarning($"The configuration plugin '{configPluginId}' names '{configuredEnumValue}' in the setting '{configMeta.SettingName}', which is no valid value. It counts as '{valueWhenUnknown}'.");
            }
            else if (!dryRun)
                Log.LogWarning($"The configuration plugin '{configPluginId}' names '{configuredEnumValue}' in the setting '{configMeta.SettingName}', which is no valid value. Ignoring it.");
        }

        if(dryRun)
            return successful;

        var settingName = SettingName(propertyExpression);
        var managedMode = ReadManagedConfigurationMode(propertyExpression, settings);
        return HandleParsedScalarValue(configPluginId, dryRun, successful, configMeta, configuredValue, managedMode, settingName);
    }

    /// <summary>
    /// Attempts to process the configuration settings from a Lua table for ISpanParsable types.
    /// </summary>
    /// <remarks>
    /// When the configuration is successfully processed, it updates the configuration metadata with the configured value.
    /// Furthermore, it locks the managed state of the configuration metadata to the provided configuration plugin ID.
    /// The setting's value is set to the configured value.
    /// </remarks>
    /// <param name="configPluginId">The ID of the related configuration plugin.</param>
    /// <param name="settings">The Lua table containing the settings to process.</param>
    /// <param name="configSelection">The expression to select the configuration class.</param>
    /// <param name="propertyExpression">The expression to select the property within the configuration class.</param>
    /// <param name="dryRun">When true, the method will not apply any changes, but only check if the configuration can be read.</param>
    /// <param name="_">An unused parameter to help with type inference. You might ignore it when calling the method.</param>
    /// <param name="validator">An optional validator for rejecting parsed values outside the setting's supported range.</param>
    /// <typeparam name="TClass">The type of the configuration class.</typeparam>
    /// <typeparam name="TValue">The type of the property within the configuration class.</typeparam>
    /// <returns>True when the configuration was successfully processed, otherwise false.</returns>
    public static bool TryProcessConfiguration<TClass, TValue>(
        Expression<Func<Data, TClass>> configSelection,
        Expression<Func<TClass, TValue>> propertyExpression,
        Guid configPluginId,
        LuaTable settings,
        bool dryRun,
        ISpanParsable<TValue>? _ = null,
        Func<TValue, bool>? validator = null)
        where TValue : struct, ISpanParsable<TValue>
    {
        //
        // Handle configured ISpanParsable values
        //

        // Check if that configuration was registered:
        if(!TryGet(configSelection, propertyExpression, out var configMeta))
            return false;

        var successful = false;
        var configuredValue = configMeta.Default;

        // Step 1 -- try to read the Lua value out of the Lua table:
        if (settings.TryGetValue(SettingsManager.ToSettingName(propertyExpression), out var configuredLuaValue))
        {
            // Step 2a -- try to read the Lua value as a string:
            if (configuredLuaValue.Type is LuaValueType.String && configuredLuaValue.TryRead<string>(out var configuredLuaValueText))
            {
                // Step 3 -- try to parse the string as the target type:
                if (TValue.TryParse(configuredLuaValueText, CultureInfo.InvariantCulture, out var configuredParsedValue)
                    && (validator?.Invoke(configuredParsedValue) ?? true))
                {
                    configuredValue = configuredParsedValue;
                    successful = true;
                }
            }

            // Step 2b -- try to read the Lua value:
            if(configuredLuaValue.TryRead<TValue>(out var configuredLuaValueInstance)
               && (validator?.Invoke(configuredLuaValueInstance) ?? true))
            {
                configuredValue = configuredLuaValueInstance;
                successful = true;
            }
        }

        if(dryRun)
            return successful;

        var settingName = SettingName(propertyExpression);
        var managedMode = ReadManagedConfigurationMode(propertyExpression, settings);
        return HandleParsedScalarValue(configPluginId, dryRun, successful, configMeta, configuredValue, managedMode, settingName);
    }

    /// <summary>
    /// Attempts to process the configuration settings from a Lua table for string values.
    /// </summary>
    /// <remarks>
    /// When the configuration is successfully processed, it updates the configuration metadata with the configured value.
    /// Furthermore, it locks the managed state of the configuration metadata to the provided configuration plugin ID.
    /// The setting's value is set to the configured value.
    /// </remarks>
    /// <param name="configPluginId">The ID of the related configuration plugin.</param>
    /// <param name="settings">The Lua table containing the settings to process.</param>
    /// <param name="configSelection">The expression to select the configuration class.</param>
    /// <param name="propertyExpression">The expression to select the property within the configuration class.</param>
    /// <param name="dryRun">When true, the method will not apply any changes, but only check if the configuration can be read.</param>
    /// <param name="convert">Turns the configured text into the value to store, e.g., a path relative to the plugin into a full one; null rejects the text. Without it, the text is stored as it is.</param>
    /// <typeparam name="TClass">The type of the configuration class.</typeparam>
    /// <returns>True when the configuration was successfully processed, otherwise false.</returns>
    public static bool TryProcessConfiguration<TClass>(
        Expression<Func<Data, TClass>> configSelection,
        Expression<Func<TClass, string>> propertyExpression,
        Guid configPluginId,
        LuaTable settings,
        bool dryRun,
        Func<string, string?>? convert = null)
    {
        return TryProcessConfiguration(configSelection, propertyExpression, string.Empty, configPluginId, settings, dryRun, convert);
    }

    /// <summary>
    /// Attempts to process the configuration settings from a Lua table for string values.
    /// </summary>
    /// <remarks>
    /// When the configuration is successfully processed, it updates the configuration metadata with the configured value.
    /// Furthermore, it locks the managed state of the configuration metadata to the provided configuration plugin ID.
    /// The setting's value is set to the configured value.
    /// </remarks>
    /// <param name="configuredType">Parameter type of the configuration entry.</param>
    /// <param name="configPluginId">The ID of the related configuration plugin.</param>
    /// <param name="settings">The Lua table containing the settings to process.</param>
    /// <param name="configSelection">The expression to select the configuration class.</param>
    /// <param name="propertyExpression">The expression to select the property within the configuration class.</param>
    /// <param name="dryRun">When true, the method will not apply any changes, but only check if the configuration can be read.</param>
    /// <param name="convert">For plain strings: turns the configured text into the value to store; null rejects the text. Without it, the text is stored as it is.</param>
    /// <typeparam name="TClass">The type of the configuration class.</typeparam>
    /// <typeparam name="TDataType">The data type of the configured value.</typeparam>
    /// <returns>True when the configuration was successfully processed, otherwise false.</returns>
    public static bool TryProcessConfiguration<TClass, TDataType>(
        Expression<Func<Data, TClass>> configSelection,
        Expression<Func<TClass, string>> propertyExpression,
        TDataType configuredType,
        Guid configPluginId,
        LuaTable settings,
        bool dryRun,
        Func<string, string?>? convert = null)
    {
        return TryProcessStringConfiguration(configSelection, propertyExpression, configuredType, configPluginId, settings, dryRun, convert, ReadManagedConfigurationMode(propertyExpression, settings));
    }

    /// <summary>
    /// Attempts to process the ID of a configuration object which a configuration plugin presets, e.g., the
    /// document template of an assistant.
    /// </summary>
    /// <remarks>
    /// Users choose among configuration objects freely, wherever they use them, so a plugin only presets
    /// the choice: the value is always a default which users can change, and the plugin cannot lock it. Its
    /// <c>.AllowUserOverride</c> companion has no effect, which the log says when a plugin sets it to false.
    /// An empty text presets no object.
    /// </remarks>
    /// <param name="configSelection">The expression to select the configuration class.</param>
    /// <param name="propertyExpression">The expression to select the property within the configuration class.</param>
    /// <param name="configPluginId">The ID of the related configuration plugin.</param>
    /// <param name="settings">The Lua table containing the settings to process.</param>
    /// <param name="dryRun">When true, the method will not apply any changes, but only check if the configuration can be read.</param>
    /// <typeparam name="TClass">The type of the configuration class.</typeparam>
    /// <returns>True when the configuration was successfully processed, otherwise false.</returns>
    public static bool TryProcessEditableDefaultId<TClass>(
        Expression<Func<Data, TClass>> configSelection,
        Expression<Func<TClass, string>> propertyExpression,
        Guid configPluginId,
        LuaTable settings,
        bool dryRun)
    {
        // A dry run comes before the actual one, so only the actual one reports the companion:
        if (!dryRun && ReadManagedConfigurationMode(propertyExpression, settings) is ManagedConfigurationMode.LOCKED && settings.TryGetValue($"{SettingsManager.ToSettingName(propertyExpression)}.AllowUserOverride", out _))
            Log.LogWarning($"The configuration plugin '{configPluginId}' sets '{SettingsManager.ToSettingName(propertyExpression)}.AllowUserOverride' to false. That setting is always a default which users can change, so the companion has no effect.");

        return TryProcessStringConfiguration(configSelection, propertyExpression, Guid.Empty, configPluginId, settings, dryRun, null, ManagedConfigurationMode.EDITABLE_DEFAULT);
    }

    private static bool TryProcessStringConfiguration<TClass, TDataType>(
        Expression<Func<Data, TClass>> configSelection,
        Expression<Func<TClass, string>> propertyExpression,
        TDataType configuredType,
        Guid configPluginId,
        LuaTable settings,
        bool dryRun,
        Func<string, string?>? convert,
        ManagedConfigurationMode managedMode)
    {
        //
        // Handle configured string values
        //

        // Check if that configuration was registered:
        if(!TryGet(configSelection, propertyExpression, out var configMeta))
            return false;

        var successful = false;
        var configuredValue = configMeta.Default;

        // Step 1 -- try to read the Lua value out of the Lua table:
        if(settings.TryGetValue(SettingsManager.ToSettingName(propertyExpression), out var configuredTextValue))
        {
            // Step 2 -- try to read the Lua value as a string:
            if(configuredTextValue.TryRead<string>(out var configuredText))
            {
                switch (configuredType)
                {
                    // Case: the read string is a Guid:
                    case Guid:
                        //
                        // An empty text selects nothing, which is also the default of these settings. This is
                        // how an organization locks a selection to none, e.g., to switch off transcription:
                        //
                        if (string.IsNullOrWhiteSpace(configuredText))
                        {
                            successful = true;
                            configuredValue = string.Empty;
                            break;
                        }

                        successful = Guid.TryParse(configuredText, out var id);
                        configuredValue = successful ? id.ToString().ToLowerInvariant() : configuredText;

                        // A dry run comes before the actual one, so only the actual one reports the text:
                        if (!successful && !dryRun)
                            Log.LogWarning($"The configuration plugin '{configPluginId}' sets '{configuredText}' for the setting '{configMeta.SettingName}', which is no valid ID. Ignoring it.");

                        break;

                    // Case: the read string is just a string:
                    case string:
                        var convertedText = convert is null ? configuredText : convert(configuredText);
                        successful = convertedText is not null;
                        configuredValue = convertedText ?? configuredText;
                        break;
                }
            }
        }

        var settingName = SettingName(propertyExpression);
        return HandleParsedScalarValue(configPluginId, dryRun, successful, configMeta, configuredValue, managedMode, settingName);
    }

    /// <summary>
    /// Attempts to process the configuration settings from a Lua table for ISpanParsable list types.
    /// </summary>
    /// <remarks>
    /// When the configuration is successfully processed, it updates the configuration metadata with the configured value.
    /// Furthermore, it locks the managed state of the configuration metadata to the provided configuration plugin ID.
    /// The setting's value is set to the configured value.
    /// </remarks>
    /// <param name="configPluginId">The ID of the related configuration plugin.</param>
    /// <param name="settings">The Lua table containing the settings to process.</param>
    /// <param name="configSelection">The expression to select the configuration class.</param>
    /// <param name="propertyExpression">The expression to select the property within the configuration class.</param>
    /// <param name="dryRun">When true, the method will not apply any changes but only check if the configuration can be read.</param>
    /// <param name="_">An unused parameter to help with type inference for ISpanParsable types. You might ignore it when calling the method.</param>
    /// <typeparam name="TClass">The type of the configuration class.</typeparam>
    /// <typeparam name="TValue">The type of the property within the configuration class. It is also the type of the list
    /// elements, which must implement ISpanParsable.</typeparam>
    /// <returns>True when the configuration was successfully processed, otherwise false.</returns>

    // ReSharper disable MethodOverloadWithOptionalParameter
    public static bool TryProcessConfiguration<TClass, TValue>(
        Expression<Func<Data, TClass>> configSelection,
        Expression<Func<TClass, IList<TValue>>> propertyExpression,
        Guid configPluginId,
        LuaTable settings,
        bool dryRun,
        ISpanParsable<TValue>? _ = null)
        where TValue : ISpanParsable<TValue>
    {
        //
        // Handle configured ISpanParsable lists
        //

        // Check if that configuration was registered:
        if (!TryGet(configSelection, propertyExpression, out var configMeta))
            return false;

        var successful = false;
        var configuredValue = configMeta.Default;

        // Step 1 -- try to read the Lua value (we expect a table) out of the Lua table:
        if (settings.TryGetValue(SettingsManager.ToSettingName(propertyExpression), out var configuredLuaList) &&
            configuredLuaList.Type is LuaValueType.Table &&
            configuredLuaList.TryRead<LuaTable>(out var valueTable))
        {
            // Determine the length of the Lua table and prepare a list to hold the parsed values:
            var len = valueTable.ArrayLength;
            var list = new List<TValue>(len);

            // Iterate over each entry in the Lua table:
            for (var index = 1; index <= len; index++)
            {
                // Retrieve the Lua value at the current index:
                var value = valueTable[index];

                // Step 2a -- try to read the Lua value as a string:
                if (value.Type is LuaValueType.String && value.TryRead<string>(out var configuredLuaValueText))
                {
                    // Step 3 -- try to parse the string as the target type:
                    if (TValue.TryParse(configuredLuaValueText, CultureInfo.InvariantCulture, out var configuredParsedValue))
                        list.Add(configuredParsedValue);
                }

                // Step 2b -- try to read the Lua value:
                if (value.TryRead<TValue>(out var configuredLuaValueInstance))
                    list.Add(configuredLuaValueInstance);
            }

            configuredValue = list;
            successful = true;
        }

        if (dryRun)
            return successful;

        return HandleParsedValue(configPluginId, dryRun, successful, configMeta, configuredValue);
    }

    // ReSharper restore MethodOverloadWithOptionalParameter

    /// <summary>
    /// Attempts to process the configuration settings from a Lua table for enum list types.
    /// </summary>
    /// <remarks>
    /// When the configuration is successfully processed, it updates the configuration metadata with the configured value.
    /// Furthermore, it locks the managed state of the configuration metadata to the provided configuration plugin ID.
    /// The setting's value is set to the configured value.
    /// </remarks>
    /// <param name="configPluginId">The ID of the related configuration plugin.</param>
    /// <param name="settings">The Lua table containing the settings to process.</param>
    /// <param name="configSelection">The expression to select the configuration class.</param>
    /// <param name="propertyExpression">The expression to select the property within the configuration class.</param>
    /// <param name="dryRun">When true, the method will not apply any changes but only check if the configuration can be read.</param>
    /// <typeparam name="TClass">The type of the configuration class.</typeparam>
    /// <typeparam name="TValue">The type of the property within the configuration class. It is also the type of the list
    /// elements, which must be an enum.</typeparam>
    /// <returns>True when the configuration was successfully processed, otherwise false.</returns>
    public static bool TryProcessConfiguration<TClass, TValue>(
        Expression<Func<Data, TClass>> configSelection,
        Expression<Func<TClass, IList<TValue>>> propertyExpression,
        Guid configPluginId,
        LuaTable settings,
        bool dryRun)
        where TValue : Enum
    {
        //
        // Handle configured enum lists
        //

        // Check if that configuration was registered:
        if(!TryGet(configSelection, propertyExpression, out var configMeta))
            return false;

        var successful = false;
        var configuredValue = configMeta.Default;

        // Step 1 -- try to read the Lua value (we expect a table) out of the Lua table:
        if (settings.TryGetValue(SettingsManager.ToSettingName(propertyExpression), out var configuredLuaList) &&
            configuredLuaList.Type is LuaValueType.Table &&
            configuredLuaList.TryRead<LuaTable>(out var valueTable))
        {
            // Determine the length of the Lua table and prepare a list to hold the parsed values:
            var len = valueTable.ArrayLength;
            var list = new List<TValue>(len);

            // Iterate over each entry in the Lua table:
            for (var index = 1; index <= len; index++)
            {
                // Retrieve the Lua value at the current index:
                var value = valueTable[index];

                // Step 2 -- try to read the Lua value as a string:
                if (value.Type is LuaValueType.String && value.TryRead<string>(out var configuredLuaValueText))
                {
                    // Step 3 -- try to parse the string as the target type:
                    if (EnumNames.TryParse(typeof(TValue), configuredLuaValueText, out var configuredEnum))
                        list.Add((TValue)configuredEnum);
                }
            }

            configuredValue = list;
            successful = true;
        }

        if(dryRun)
            return successful;

        return HandleParsedValue(configPluginId, dryRun, successful, configMeta, configuredValue);
    }

    /// <summary>
    /// Attempts to process the configuration settings from a Lua table for string list types.
    /// </summary>
    /// <remarks>
    /// When the configuration is successfully processed, it updates the configuration metadata with the configured value.
    /// Furthermore, it locks the managed state of the configuration metadata to the provided configuration plugin ID.
    /// The setting's value is set to the configured value.
    /// </remarks>
    /// <param name="configPluginId">The ID of the related configuration plugin.</param>
    /// <param name="settings">The Lua table containing the settings to process.</param>
    /// <param name="configSelection">The expression to select the configuration class.</param>
    /// <param name="propertyExpression">The expression to select the property within the configuration class.</param>
    /// <param name="dryRun">When true, the method will not apply any changes but only check if the configuration can be read.</param>
    /// <typeparam name="TClass">The type of the configuration class.</typeparam>
    /// <returns>True when the configuration was successfully processed, otherwise false.</returns>
    public static bool TryProcessConfiguration<TClass>(
        Expression<Func<Data, TClass>> configSelection,
        Expression<Func<TClass, IList<string>>> propertyExpression,
        Guid configPluginId,
        LuaTable settings,
        bool dryRun)
    {
        //
        // Handle configured string lists
        //

        // Check if that configuration was registered:
        if(!TryGet(configSelection, propertyExpression, out var configMeta))
            return false;

        var successful = false;
        var configuredValue = configMeta.Default;

        // Step 1 -- try to read the Lua value (we expect a table) out of the Lua table:
        if (settings.TryGetValue(SettingsManager.ToSettingName(propertyExpression), out var configuredLuaList) &&
            configuredLuaList.Type is LuaValueType.Table &&
            configuredLuaList.TryRead<LuaTable>(out var valueTable))
        {
            // Determine the length of the Lua table and prepare a list to hold the parsed values:
            var len = valueTable.ArrayLength;
            var list = new List<string>(len);

            // Iterate over each entry in the Lua table:
            for (var index = 1; index <= len; index++)
            {
                // Retrieve the Lua value at the current index:
                var value = valueTable[index];

                // Step 2 -- try to read the Lua value as a string:
                if (value.Type is LuaValueType.String && value.TryRead<string>(out var configuredLuaValueText))
                    list.Add(configuredLuaValueText);
            }

            configuredValue = list;
            successful = true;
        }

        if(dryRun)
            return successful;

        var settingName = SettingName(propertyExpression);
        var managedMode = ReadManagedConfigurationMode(propertyExpression, settings);
        return HandleParsedScalarValue(configPluginId, dryRun, successful, configMeta, configuredValue, managedMode, settingName);
    }

    /// <summary>
    /// Attempts to process the configuration settings from a Lua table for ISpanParsable set types.
    /// </summary>
    /// <remarks>
    /// When the configuration is successfully processed, it updates the configuration metadata with the configured value.
    /// Furthermore, it locks the managed state of the configuration metadata to the provided configuration plugin ID.
    /// The setting's value is set to the configured value.
    /// </remarks>
    /// <param name="configPluginId">The ID of the related configuration plugin.</param>
    /// <param name="settings">The Lua table containing the settings to process.</param>
    /// <param name="configSelection">The expression to select the configuration class.</param>
    /// <param name="propertyExpression">The expression to select the property within the configuration class.</param>
    /// <param name="dryRun">When true, the method will not apply any changes but only check if the configuration can be read.</param>
    /// <param name="_">An unused parameter to help with type inference for ISpanParsable types. You might ignore it when calling the method.</param>
    /// <typeparam name="TClass">The type of the configuration class.</typeparam>
    /// <typeparam name="TValue">The type of the property within the configuration class. It is also the type of the set
    /// elements, which must implement ISpanParsable.</typeparam>
    /// <returns>True when the configuration was successfully processed, otherwise false.</returns>

    // ReSharper disable MethodOverloadWithOptionalParameter
    public static bool TryProcessConfiguration<TClass, TValue>(
        Expression<Func<Data, TClass>> configSelection,
        Expression<Func<TClass, ISet<TValue>>> propertyExpression,
        Guid configPluginId,
        LuaTable settings,
        bool dryRun,
        ISpanParsable<TValue>? _ = null)
        where TValue : ISpanParsable<TValue>
    {
        //
        // Handle configured ISpanParsable sets
        //

        // Check if that configuration was registered:
        if (!TryGet(configSelection, propertyExpression, out var configMeta))
            return false;

        var successful = false;
        var configuredValue = configMeta.Default;

        // Step 1 -- try to read the Lua value (we expect a table) out of the Lua table:
        if (settings.TryGetValue(SettingsManager.ToSettingName(propertyExpression), out var configuredLuaList) &&
            configuredLuaList.Type is LuaValueType.Table &&
            configuredLuaList.TryRead<LuaTable>(out var valueTable))
        {
            // Determine the length of the Lua table and prepare a set to hold the parsed values:
            var len = valueTable.ArrayLength;
            var set = new HashSet<TValue>(len);

            // Iterate over each entry in the Lua table:
            for (var index = 1; index <= len; index++)
            {
                // Retrieve the Lua value at the current index:
                var value = valueTable[index];

                // Step 2a -- try to read the Lua value as a string:
                if (value.Type is LuaValueType.String && value.TryRead<string>(out var configuredLuaValueText))
                {
                    // Step 3 -- try to parse the string as the target type:
                    if (TValue.TryParse(configuredLuaValueText, CultureInfo.InvariantCulture, out var configuredParsedValue))
                        set.Add(configuredParsedValue);
                }

                // Step 2b -- try to read the Lua value:
                if (value.TryRead<TValue>(out var configuredLuaValueInstance))
                    set.Add(configuredLuaValueInstance);
            }

            configuredValue = set;
            successful = true;
        }

        if (dryRun)
            return successful;

        return HandleParsedValue(configPluginId, dryRun, successful, configMeta, configuredValue);
    }

    // ReSharper restore MethodOverloadWithOptionalParameter

    /// <summary>
    /// Attempts to process the configuration settings from a Lua table for enum set types.
    /// </summary>
    /// <remarks>
    /// When the configuration is successfully processed, it updates the configuration metadata with the configured value.
    /// Furthermore, it locks the managed state of the configuration metadata to the provided configuration plugin ID.
    /// The setting's value is set to the configured value.
    /// </remarks>
    /// <param name="configPluginId">The ID of the related configuration plugin.</param>
    /// <param name="settings">The Lua table containing the settings to process.</param>
    /// <param name="configSelection">The expression to select the configuration class.</param>
    /// <param name="propertyExpression">The expression to select the property within the configuration class.</param>
    /// <param name="dryRun">When true, the method will not apply any changes but only check if the configuration can be read.</param>
    /// <typeparam name="TClass">The type of the configuration class.</typeparam>
    /// <typeparam name="TValue">The type of the property within the configuration class. It is also the type of the set
    /// elements, which must be an enum.</typeparam>
    /// <returns>True when the configuration was successfully processed, otherwise false.</returns>
    public static bool TryProcessConfiguration<TClass, TValue>(
        Expression<Func<Data, TClass>> configSelection,
        Expression<Func<TClass, ISet<TValue>>> propertyExpression,
        Guid configPluginId,
        LuaTable settings,
        bool dryRun)
        where TValue : Enum
    {
        //
        // Handle configured enum sets
        //

        // Check if that configuration was registered:
        if(!TryGet(configSelection, propertyExpression, out var configMeta))
            return false;

        var successful = false;
        var configuredValue = configMeta.Default;

        // Step 1 -- try to read the Lua value (we expect a table) out of the Lua table:
        if (settings.TryGetValue(SettingsManager.ToSettingName(propertyExpression), out var configuredLuaList) &&
            configuredLuaList.Type is LuaValueType.Table &&
            configuredLuaList.TryRead<LuaTable>(out var valueTable))
        {
            // Determine the length of the Lua table and prepare a set to hold the parsed values:
            var len = valueTable.ArrayLength;
            var set = new HashSet<TValue>(len);

            // Iterate over each entry in the Lua table:
            for (var index = 1; index <= len; index++)
            {
                // Retrieve the Lua value at the current index:
                var value = valueTable[index];

                // Step 2 -- try to read the Lua value as a string:
                if (value.Type is LuaValueType.String && value.TryRead<string>(out var configuredLuaValueText))
                {
                    // Step 3 -- try to parse the string as the target type:
                    if (EnumNames.TryParse(typeof(TValue), configuredLuaValueText, out var configuredEnum))
                        set.Add((TValue)configuredEnum);

                    //
                    // Dropped, but not quietly: such a set may prohibit something, and a typo would
                    // otherwise leave it allowed without anybody noticing. A dry run comes before
                    // the actual one, so only the actual one reports it:
                    //
                    else if (!dryRun)
                        Log.LogWarning($"The configuration plugin '{configPluginId}' names '{configuredLuaValueText}' in the setting '{configMeta.SettingName}', which is no valid value. Ignoring it.");
                }
            }

            configuredValue = set;
            successful = true;
        }

        if(dryRun)
            return successful;

        return HandleParsedValue(configPluginId, dryRun, successful, configMeta, configuredValue);
    }

    /// <summary>
    /// Attempts to process additive plugin contributions for enum set settings from a Lua table.
    /// The contributed values are merged into the existing set, and the setting remains unlocked
    /// so users can add additional values.
    /// </summary>
    /// <param name="configPluginId">The ID of the related configuration plugin.</param>
    /// <param name="settings">The Lua table containing the settings to process.</param>
    /// <param name="configSelection">The expression to select the configuration class.</param>
    /// <param name="propertyExpression">The expression to select the property within the configuration class.</param>
    /// <param name="dryRun">When true, the method will not apply any changes but only check if the configuration can be read.</param>
    /// <typeparam name="TClass">The type of the configuration class.</typeparam>
    /// <typeparam name="TValue">The type of the property within the configuration class. It is also the type of the set
    /// elements, which must be an enum.</typeparam>
    /// <returns>True when the configuration was successfully processed, otherwise false.</returns>
    public static bool TryProcessConfigurationWithPluginContribution<TClass, TValue>(
        Expression<Func<Data, TClass>> configSelection,
        Expression<Func<TClass, ISet<TValue>>> propertyExpression,
        Guid configPluginId,
        LuaTable settings,
        bool dryRun)
        where TValue : Enum
    {
        //
        // Handle configured enum sets (additive merge)
        //

        // Check if that configuration was registered:
        if (!TryGet(configSelection, propertyExpression, out var configMeta))
            return false;

        var successful = false;
        var configuredValue = new HashSet<TValue>();

        // Step 1 -- try to read the Lua value (we expect a table) out of the Lua table:
        if (settings.TryGetValue(SettingsManager.ToSettingName(propertyExpression), out var configuredLuaList) &&
            configuredLuaList.Type is LuaValueType.Table &&
            configuredLuaList.TryRead<LuaTable>(out var valueTable))
        {
            // Determine the length of the Lua table and prepare a set to hold the parsed values:
            var len = valueTable.ArrayLength;
            var set = new HashSet<TValue>(len);

            // Iterate over each entry in the Lua table:
            for (var index = 1; index <= len; index++)
            {
                // Retrieve the Lua value at the current index:
                var value = valueTable[index];

                // Step 2 -- try to read the Lua value as a string:
                if (value.Type is LuaValueType.String && value.TryRead<string>(out var configuredLuaValueText))
                {
                    // Step 3 -- try to parse the string as the target type:
                    if (EnumNames.TryParse(typeof(TValue), configuredLuaValueText, out var configuredEnum))
                        set.Add((TValue)configuredEnum);
                }
            }

            configuredValue = set;
            successful = true;
        }

        if (dryRun)
            return successful;

        //
        // Contributions need no protection against a takeover: every configuration plugin has its
        // own contribution, so no plugin can replace or drop the contribution of another one. This
        // is also why a local configuration plugin may contribute next to one of an organization.
        //
        if (successful)
        {
            var configInstance = configSelection.Compile().Invoke(SettingsManagerAccess.ConfigurationData);
            var currentValue = propertyExpression.Compile().Invoke(configInstance);
            var merged = new HashSet<TValue>(currentValue);
            merged.UnionWith(configuredValue);
            configMeta.SetValue(merged);
            configMeta.SetPluginContribution(new HashSet<TValue>(configuredValue), configPluginId);
        }
        else
            configMeta.RemovePluginContribution(configPluginId);

        if (configMeta.IsLocked && configMeta.LockedByConfigPluginId == configPluginId)
            configMeta.UnlockConfiguration();

        return successful;
    }

    /// <summary>
    /// Attempts to process the configuration settings from a Lua table for string set types.
    /// </summary>
    /// <remarks>
    /// When the configuration is successfully processed, it updates the configuration metadata with the configured value.
    /// Without allowEditableDefault, it locks the managed state of the configuration metadata to the provided
    /// configuration plugin ID, and the setting's value is set to the configured value. With allowEditableDefault and
    /// AllowUserOverride = true, the configured value is an organization default instead, which the user may change.
    /// </remarks>
    /// <param name="configPluginId">The ID of the related configuration plugin.</param>
    /// <param name="settings">The Lua table containing the settings to process.</param>
    /// <param name="configSelection">The expression to select the configuration class.</param>
    /// <param name="propertyExpression">The expression to select the property within the configuration class.</param>
    /// <param name="dryRun">When true, the method will not apply any changes but only check if the configuration can be read.</param>
    /// <typeparam name="TClass">The type of the configuration class.</typeparam>
    /// <param name="allowEditableDefault">True when the plugin may offer the set as an editable default with AllowUserOverride. Without it, the set is always locked, as for the switched-off tools, where an override would let users undo what the organization forbade.</param>
    /// <returns>True when the configuration was successfully processed, otherwise false.</returns>
    public static bool TryProcessConfiguration<TClass>(
        Expression<Func<Data, TClass>> configSelection,
        Expression<Func<TClass, ISet<string>>> propertyExpression,
        Guid configPluginId,
        LuaTable settings,
        bool dryRun,
        bool allowEditableDefault = false)
    {
        //
        // Handle configured string sets
        //

        // Check if that configuration was registered:
        if(!TryGet(configSelection, propertyExpression, out var configMeta))
            return false;

        var successful = false;
        var configuredValue = configMeta.Default;

        // Step 1 -- try to read the Lua value (we expect a table) out of the Lua table:
        if (settings.TryGetValue(SettingsManager.ToSettingName(propertyExpression), out var configuredLuaList) &&
            configuredLuaList.Type is LuaValueType.Table &&
            configuredLuaList.TryRead<LuaTable>(out var valueTable))
        {
            // Determine the length of the Lua table and prepare a set to hold the parsed values:
            var len = valueTable.ArrayLength;
            var set = new HashSet<string>(len);

            // Iterate over each entry in the Lua table:
            for (var index = 1; index <= len; index++)
            {
                // Retrieve the Lua value at the current index:
                var value = valueTable[index];

                // Step 2 -- try to read the Lua value as a string:
                if (value.Type is LuaValueType.String && value.TryRead<string>(out var configuredLuaValueText))
                    set.Add(configuredLuaValueText);
            }

            configuredValue = set;
            successful = true;
        }

        if(dryRun)
            return successful;

        if (!allowEditableDefault)
            return HandleParsedValue(configPluginId, dryRun, successful, configMeta, configuredValue);

        var settingName = SettingName(propertyExpression);
        var managedMode = ReadManagedConfigurationMode(propertyExpression, settings);
        return HandleParsedScalarValue(configPluginId, dryRun, successful, configMeta, configuredValue, managedMode, settingName);
    }

    /// <summary>
    /// Attempts to process the configuration settings from a Lua table for string dictionary types.
    /// </summary>
    /// <remarks>
    /// When the configuration is successfully processed, it updates the configuration metadata with the configured value.
    /// Furthermore, it locks the managed state of the configuration metadata to the provided configuration plugin ID.
    /// The setting's value is set to the configured value.
    /// </remarks>
    /// <param name="configPluginId">The ID of the related configuration plugin.</param>
    /// <param name="settings">The Lua table containing the settings to process.</param>
    /// <param name="configSelection">The expression to select the configuration class.</param>
    /// <param name="propertyExpression">The expression to select the property within the configuration class.</param>
    /// <param name="dryRun">When true, the method will not apply any changes but only check if the configuration can be read.</param>
    /// <typeparam name="TClass">The type of the configuration class.</typeparam>
    /// <returns>True when the configuration was successfully processed, otherwise false.</returns>
    public static bool TryProcessConfiguration<TClass>(
        Expression<Func<Data, TClass>> configSelection,
        Expression<Func<TClass, IDictionary<string, string>>> propertyExpression,
        Guid configPluginId,
        LuaTable settings,
        bool dryRun)
    {
        //
        // Handle configured string dictionaries (both keys and values are strings)
        //

        // Check if that configuration was registered:
        if(!TryGet(configSelection, propertyExpression, out var configMeta))
            return false;

        var successful = false;
        var configuredValue = CloneStringDictionary(configMeta.Default);

        // Step 1 -- try to read the Lua value (we expect a table) out of the Lua table:
        if (settings.TryGetValue(SettingsManager.ToSettingName(propertyExpression), out var configuredLuaList) &&
            configuredLuaList.Type is LuaValueType.Table &&
            configuredLuaList.TryRead<LuaTable>(out var valueTable))
        {
            // Determine the length of the Lua table and prepare a dictionary to hold the parsed key-value pairs.
            // Instead of using ArrayLength, we use HashMapCount to get the number of key-value pairs:
            var len = valueTable.HashMapCount;
            if (len > 0)
                configuredValue.Clear();

            // In order to iterate over all key-value pairs in the Lua table, we have to use TryGetNext.
            // Thus, we initialize the previous key variable to Nil and keep calling TryGetNext until
            // there are no more pairs:
            var previousKey = LuaValue.Nil;
            while(valueTable.TryGetNext(previousKey, out var pair))
            {
                // Update the previous key for the next iteration:
                previousKey = pair.Key;

                // Try to read both the key and the value as strings:
                var hadKey = pair.Key.TryRead<string>(out var key);
                var hadValue = pair.Value.TryRead<string>(out var value);

                // If both key and value were read successfully, add them to the dictionary:
                if (hadKey && hadValue)
                    configuredValue[key] = value;
            }

            successful = true;
        }

        if(dryRun)
            return successful;

        var settingName = SettingName(propertyExpression);
        var managedMode = ReadManagedConfigurationMode(propertyExpression, settings);
        return HandleParsedScalarValue(configPluginId, dryRun, successful, configMeta, configuredValue, managedMode, settingName);
    }

    /// <summary>
    /// Attempts to process the configuration settings from a Lua table for enum dictionary types.
    /// </summary>
    /// <remarks>
    /// When the configuration is successfully processed, it updates the configuration metadata with the configured value.
    /// Furthermore, it applies the configured managed state to the provided configuration plugin ID.
    /// The setting's value is set to the configured value when locked or when the editable default should apply.
    /// </remarks>
    /// <param name="configPluginId">The ID of the related configuration plugin.</param>
    /// <param name="settings">The Lua table containing the settings to process.</param>
    /// <param name="configSelection">The expression to select the configuration class.</param>
    /// <param name="propertyExpression">The expression to select the property within the configuration class.</param>
    /// <param name="dryRun">When true, the method will not apply any changes but only check if the configuration can be read.</param>
    /// <typeparam name="TClass">The type of the configuration class.</typeparam>
    /// <typeparam name="TKey">The enum type of the dictionary keys.</typeparam>
    /// <typeparam name="TValue">The enum type of the dictionary values.</typeparam>
    /// <returns>True when the configuration was successfully processed, otherwise false.</returns>
    public static bool TryProcessConfiguration<TClass, TKey, TValue>(
        Expression<Func<Data, TClass>> configSelection,
        Expression<Func<TClass, Dictionary<TKey, TValue>>> propertyExpression,
        Guid configPluginId,
        LuaTable settings,
        bool dryRun)
        where TKey : struct, Enum
        where TValue : struct, Enum
    {
        //
        // Handle configured enum dictionaries (Lua keys and values are strings)
        //

        // Check if that configuration was registered:
        if(!TryGet(configSelection, propertyExpression, out var configMeta))
            return false;

        var successful = false;
        var configuredValue = new Dictionary<TKey, TValue>(configMeta.Default);

        // Step 1 -- try to read the Lua value (we expect a table) out of the Lua table:
        if (settings.TryGetValue(SettingsManager.ToSettingName(propertyExpression), out var configuredLuaList) &&
            configuredLuaList.Type is LuaValueType.Table &&
            configuredLuaList.TryRead<LuaTable>(out var valueTable))
        {
            configuredValue.Clear();

            // In order to iterate over all key-value pairs in the Lua table, we have to use TryGetNext.
            // Thus, we initialize the previous key variable to Nil and keep calling TryGetNext until
            // there are no more pairs:
            var previousKey = LuaValue.Nil;
            while(valueTable.TryGetNext(previousKey, out var pair))
            {
                // Update the previous key for the next iteration:
                previousKey = pair.Key;

                // Try to read both the key and the value as strings:
                var hadKey = pair.Key.TryRead<string>(out var keyText);
                var hadValue = pair.Value.TryRead<string>(out var valueText);

                // If both key and value were read successfully, parse and add them to the dictionary:
                if (hadKey
                    && hadValue
                    && EnumNames.TryParseName<TKey>(keyText, out var key)
                    && EnumNames.TryParseName<TValue>(valueText, out var value))
                    configuredValue[key] = value;

                // A dry run comes before the actual one, so only the actual one reports the entry:
                else if (!dryRun)
                    Log.LogWarning($"The configuration plugin '{configPluginId}' has the entry '{pair.Key}' = '{pair.Value}' in the setting '{configMeta.SettingName}', which is no valid entry. Ignoring it.");
            }

            successful = true;
        }

        if(dryRun)
            return successful;

        var settingName = SettingName(propertyExpression);
        var managedMode = ReadManagedConfigurationMode(propertyExpression, settings);
        return HandleParsedScalarValue(configPluginId, dryRun, successful, configMeta, configuredValue, managedMode, settingName);
    }

    /// <summary>
    /// Attempts to process the configuration settings from a Lua table for dictionaries which map enum keys to texts.
    /// </summary>
    /// <remarks>
    /// When the configuration is successfully processed, it updates the configuration metadata with the configured value.
    /// Furthermore, it applies the configured managed state to the provided configuration plugin ID.
    /// The setting's value is set to the configured value when locked or when the editable default should apply.
    /// A key which names no member of the enum is passed over, as with the enum dictionaries.
    /// </remarks>
    /// <param name="configPluginId">The ID of the related configuration plugin.</param>
    /// <param name="settings">The Lua table containing the settings to process.</param>
    /// <param name="configSelection">The expression to select the configuration class.</param>
    /// <param name="propertyExpression">The expression to select the property within the configuration class.</param>
    /// <param name="dryRun">When true, the method will not apply any changes but only check if the configuration can be read.</param>
    /// <typeparam name="TClass">The type of the configuration class.</typeparam>
    /// <typeparam name="TKey">The enum type of the dictionary keys.</typeparam>
    /// <returns>True when the configuration was successfully processed, otherwise false.</returns>
    public static bool TryProcessConfiguration<TClass, TKey>(
        Expression<Func<Data, TClass>> configSelection,
        Expression<Func<TClass, Dictionary<TKey, string>>> propertyExpression,
        Guid configPluginId,
        LuaTable settings,
        bool dryRun)
        where TKey : struct, Enum
    {
        //
        // Handle configured dictionaries of enum keys and texts (Lua keys and values are strings)
        //

        // Check if that configuration was registered:
        if(!TryGet(configSelection, propertyExpression, out var configMeta))
            return false;

        var successful = false;
        var configuredValue = new Dictionary<TKey, string>(configMeta.Default);

        // Step 1 -- try to read the Lua value (we expect a table) out of the Lua table:
        if (settings.TryGetValue(SettingsManager.ToSettingName(propertyExpression), out var configuredLuaList) &&
            configuredLuaList.Type is LuaValueType.Table &&
            configuredLuaList.TryRead<LuaTable>(out var valueTable))
        {
            configuredValue.Clear();

            // In order to iterate over all key-value pairs in the Lua table, we have to use TryGetNext.
            // Thus, we initialize the previous key variable to Nil and keep calling TryGetNext until
            // there are no more pairs:
            var previousKey = LuaValue.Nil;
            while(valueTable.TryGetNext(previousKey, out var pair))
            {
                // Update the previous key for the next iteration:
                previousKey = pair.Key;

                // Try to read both the key and the value as strings:
                var hadKey = pair.Key.TryRead<string>(out var keyText);
                var hadValue = pair.Value.TryRead<string>(out var valueText);

                // If both were read successfully and the key names a member of the enum, add them to the dictionary:
                if (hadKey && hadValue && EnumNames.TryParseName<TKey>(keyText, out var key))
                    configuredValue[key] = valueText;
            }

            successful = true;
        }

        if(dryRun)
            return successful;

        var settingName = SettingName(propertyExpression);
        var managedMode = ReadManagedConfigurationMode(propertyExpression, settings);
        return HandleParsedScalarValue(configPluginId, dryRun, successful, configMeta, configuredValue, managedMode, settingName);
    }

    /// <summary>
    /// Attempts to process the configuration settings from a Lua table for dictionaries which map numbers to enum values.
    /// </summary>
    /// <remarks>
    /// When the configuration is successfully processed, it updates the configuration metadata with the configured value.
    /// Furthermore, it applies the configured managed state to the provided configuration plugin ID.
    /// The setting's value is set to the configured value when locked or when the editable default should apply.
    /// The numbers count from 1, like the slides of a presentation. An entry whose key is no such number or
    /// whose value names no member of the enum is passed over with a warning, since the plugin's author
    /// would otherwise never learn why the entry has no effect.
    /// </remarks>
    /// <param name="configPluginId">The ID of the related configuration plugin.</param>
    /// <param name="settings">The Lua table containing the settings to process.</param>
    /// <param name="configSelection">The expression to select the configuration class.</param>
    /// <param name="propertyExpression">The expression to select the property within the configuration class.</param>
    /// <param name="dryRun">When true, the method will not apply any changes but only check if the configuration can be read.</param>
    /// <typeparam name="TClass">The type of the configuration class.</typeparam>
    /// <typeparam name="TValue">The enum type of the dictionary values.</typeparam>
    /// <returns>True when the configuration was successfully processed, otherwise false.</returns>
    public static bool TryProcessConfiguration<TClass, TValue>(
        Expression<Func<Data, TClass>> configSelection,
        Expression<Func<TClass, Dictionary<int, TValue>>> propertyExpression,
        Guid configPluginId,
        LuaTable settings,
        bool dryRun)
        where TValue : struct, Enum
    {
        //
        // Handle configured dictionaries of numbers and enum values (Lua keys are numbers, values are strings)
        //

        // Check if that configuration was registered:
        if(!TryGet(configSelection, propertyExpression, out var configMeta))
            return false;

        var successful = false;
        var configuredValue = new Dictionary<int, TValue>(configMeta.Default);

        // Step 1 -- try to read the Lua value (we expect a table) out of the Lua table:
        if (settings.TryGetValue(SettingsManager.ToSettingName(propertyExpression), out var configuredLuaList) &&
            configuredLuaList.Type is LuaValueType.Table &&
            configuredLuaList.TryRead<LuaTable>(out var valueTable))
        {
            configuredValue.Clear();

            // In order to iterate over all key-value pairs in the Lua table, we have to use TryGetNext.
            // Thus, we initialize the previous key variable to Nil and keep calling TryGetNext until
            // there are no more pairs:
            var previousKey = LuaValue.Nil;
            while(valueTable.TryGetNext(previousKey, out var pair))
            {
                // Update the previous key for the next iteration:
                previousKey = pair.Key;

                // Try to read the key as a number and the value as a string:
                var hadKey = pair.Key.TryRead<int>(out var key) && pair.Key.Type is LuaValueType.Number && key > 0;
                var hadValue = pair.Value.TryRead<string>(out var valueText);

                // If both were read successfully and the value names a member of the enum, add them to the dictionary:
                if (hadKey && hadValue && EnumNames.TryParseName<TValue>(valueText, out var value))
                    configuredValue[key] = value;

                // A dry run comes before the actual one, so only the actual one reports the entry:
                else if (!dryRun)
                    Log.LogWarning($"The configuration plugin '{configPluginId}' has the entry '{pair.Key}' = '{pair.Value}' in the setting '{configMeta.SettingName}', which is no valid entry. The keys are numbers from 1, and the values are names of options. Ignoring it.");
            }

            successful = true;
        }

        if(dryRun)
            return successful;

        var settingName = SettingName(propertyExpression);
        var managedMode = ReadManagedConfigurationMode(propertyExpression, settings);
        return HandleParsedScalarValue(configPluginId, dryRun, successful, configMeta, configuredValue, managedMode, settingName);
    }

    /// <summary>
    /// Handles the parsed configuration value based on whether the parsing was successful and whether it's a dry run.
    /// </summary>
    /// <param name="configPluginId">The ID of the related configuration plugin.</param>
    /// <param name="dryRun">When true, no changes will be applied.</param>
    /// <param name="successful">Indicates whether the configuration value was successfully parsed.</param>
    /// <param name="configMeta">The configuration metadata.</param>
    /// <param name="configuredValue">>The parsed configuration value.</param>
    /// <typeparam name="TClass">The type of the configuration class.</typeparam>
    /// <typeparam name="TValue">The type of the configuration property value.</typeparam>
    /// <returns>True when the configuration was successfully processed, otherwise false.</returns>
    private static bool HandleParsedValue<TClass, TValue>(
        Guid configPluginId,
        bool dryRun,
        bool successful,
        ConfigMeta<TClass, TValue> configMeta,
        TValue configuredValue)
    {
        if(dryRun)
            return successful;

        //
        // The setting might belong to the IT department of an organization. In that case, no local
        // configuration plugin may touch it, no matter what it declares. A plugin which does not
        // declare the setting touches nothing below unless it owns the setting, so we ask only when it
        // declares the setting. Otherwise, the log would report every local plugin for every setting
        // of the organization:
        //
        if (successful && !MayManageSetting(configPluginId, configMeta))
            return false;

        //
        // Remember the value the user had chosen before any configuration plugin took this setting
        // over. Once no plugin manages it anymore, we hand that value back to the user:
        //
        if (successful)
            configMeta.CaptureUserValueSnapshot();

        switch (successful)
        {
            case true:
                //
                // Case: the setting was configured, and we could read the value successfully.
                //

                // Set the configured value and lock the configuration:
                configMeta.SetValue(configuredValue);
                configMeta.LockConfiguration(configPluginId);
                break;

            case false when configMeta.IsLocked && configMeta.LockedByConfigPluginId == configPluginId:
                //
                // Case: the setting was configured previously, but we could not read the value successfully.
                // This happens when the setting was removed from the configuration plugin. We handle that
                // case only when the setting was locked and managed by the same configuration plugin.
                //
                // The other case, when the setting was locked and managed by a different configuration plugin,
                // is handled by the CleanupLeftOverManagedConfigurations method, which checks if the configuration
                // plugin is still available. If it is not available, it resets the locked state of the
                // configuration setting, allowing it to be reconfigured by a different plugin or left unchanged.
                //
                configMeta.ResetLockedConfiguration();
                break;

            case false:
                //
                // Case: the setting was not configured, or we could not read the value successfully.
                // We do not change the setting, and it remains at whatever value it had before.
                //
                break;
        }

        return successful;
    }

    private static bool HandleParsedScalarValue<TClass, TValue>(
        Guid configPluginId,
        bool dryRun,
        bool successful,
        ConfigMeta<TClass, TValue> configMeta,
        TValue configuredValue,
        ManagedConfigurationMode managedMode,
        string settingName)
    {
        if (dryRun)
            return successful;

        //
        // The setting might belong to the IT department of an organization. In that case, no local
        // configuration plugin may touch it, no matter what it declares. A plugin which does not
        // declare the setting touches nothing below unless it owns the setting, so we ask only when it
        // declares the setting. Otherwise, the log would report every local plugin for every setting
        // of the organization:
        //
        if (successful && !MayManageSetting(configPluginId, configMeta))
            return false;

        //
        // Remember the value the user had chosen before any configuration plugin took this setting
        // over. Once no plugin manages it anymore, we hand that value back to the user. This has to
        // happen before the managed state below changes, because only an unmanaged setting holds a
        // value which belongs to the user:
        //
        if (successful)
            configMeta.CaptureUserValueSnapshot();

        switch (successful)
        {
            case true when managedMode is ManagedConfigurationMode.LOCKED:
                ClearEditableDefaultState(settingName);
                configMeta.ClearEditableDefaultConfiguration();
                configMeta.SetValue(configuredValue);
                configMeta.LockConfiguration(configPluginId);
                break;

            case true when managedMode is ManagedConfigurationMode.EDITABLE_DEFAULT:
                var currentValueSerialized = SerializeManagedScalarValue(configMeta.GetValue());
                var configuredValueSerialized = SerializeManagedScalarValue(configuredValue);

                string lastAppliedValue;
                if (!TryGetEditableDefaultState(settingName, out var editableDefaultState))
                {
                    configMeta.SetValue(configuredValue);
                    lastAppliedValue = configuredValueSerialized;
                }
                else
                {
                    lastAppliedValue = editableDefaultState.LastAppliedValue;
                    if (string.Equals(currentValueSerialized, lastAppliedValue, StringComparison.Ordinal))
                    {
                        configMeta.SetValue(configuredValue);
                        lastAppliedValue = configuredValueSerialized;
                    }
                }

                SetEditableDefaultState(settingName, configPluginId, lastAppliedValue);
                configMeta.UnlockConfiguration();
                configMeta.SetEditableDefaultConfiguration(configPluginId);
                break;

            case false when configMeta.IsLocked && configMeta.LockedByConfigPluginId == configPluginId:
                configMeta.ResetLockedConfiguration();
                break;

            case false when configMeta.ManagedMode is ManagedConfigurationMode.EDITABLE_DEFAULT
                            && TryGetEditableDefaultState(settingName, out var editableDefaultStateToRemove)
                            && editableDefaultStateToRemove.ConfigPluginId == configPluginId:
                configMeta.ResetEditableDefaultConfiguration(HasUserChangedEditableDefault(configMeta, editableDefaultStateToRemove));
                ClearEditableDefaultState(settingName);
                break;
        }

        return successful;
    }

    private static ManagedConfigurationMode ReadManagedConfigurationMode<TClass, TValue>(
        Expression<Func<TClass, TValue>> propertyExpression,
        LuaTable settings)
    {
        var allowUserOverrideSettingName = $"{SettingsManager.ToSettingName(propertyExpression)}.AllowUserOverride";
        if (!settings.TryGetValue(allowUserOverrideSettingName, out var allowUserOverrideValue))
            return ManagedConfigurationMode.LOCKED;

        if (allowUserOverrideValue.TryRead<bool>(out var allowUserOverride))
            return allowUserOverride ? ManagedConfigurationMode.EDITABLE_DEFAULT : ManagedConfigurationMode.LOCKED;

        if (allowUserOverrideValue.TryRead<string>(out var allowUserOverrideText) && bool.TryParse(allowUserOverrideText, out allowUserOverride))
            return allowUserOverride ? ManagedConfigurationMode.EDITABLE_DEFAULT : ManagedConfigurationMode.LOCKED;

        return ManagedConfigurationMode.LOCKED;
    }

    internal static string SerializeManagedScalarValue<TValue>(TValue value) => value switch
    {
        null => string.Empty,
        string text => text,

        //
        // Tables of texts, i.e., the tool tables, keep the form they were stored in before they shared
        // this method with the other settings. The settings of installed versions hold the last applied
        // editable default in that form, and any other form would make each of them look as if the user
        // had changed it, so that the organization could never update it again:
        //
        IDictionary<string, string> texts => string.Join("\n", texts
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => $"{pair.Key}={pair.Value}")),

        System.Collections.IDictionary dictionary => string.Join(";", dictionary.Keys
            .Cast<object>()
            .OrderBy(SerializeManagedItem, StringComparer.Ordinal)
            .Select(key => $"{SerializeManagedItem(key)}:{SerializeManagedItem(dictionary[key])}")),
        System.Collections.IEnumerable enumerable => string.Join(";", enumerable
            .Cast<object>()
            .Select(SerializeManagedItem)
            .Order(StringComparer.Ordinal)),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),

        _ => value.ToString() ?? string.Empty,
    };

    /// <summary>
    /// Writes a key, a value, or an item of a collection the same way on every computer, as the scalars above.
    /// </summary>
    /// <remarks>
    /// For the types of today's settings, i.e., whole numbers, enums, and texts, this is the form they were stored in
    /// before; a number with a fraction or a date would otherwise follow the region settings of the computer.
    /// </remarks>
    private static string SerializeManagedItem(object? item) => item switch
    {
        null => string.Empty,
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => item.ToString() ?? string.Empty,
    };

    private static Dictionary<string, string> CloneStringDictionary(IDictionary<string, string> values) => new(values, StringComparer.Ordinal);
}
