using AIStudio.Settings;
using AIStudio.Tools.Rust;

using Lua;

namespace AIStudio.Tools.PluginSystem;

/// <summary>
/// Reads the PowerPoint template of the Slide Assistant from the path which configuration plugins gave up to
/// AI Studio v26.11.1.
/// </summary>
/// <remarks>
/// Compatibility shim, remove after 2027-05-31, see documentation/compatibility-shims/2026-11-slide-template-path.md.
/// Version v26.11.2 chooses the template among the format templates, in DataSlideBuilder.PreselectedFormatTemplate,
/// which takes the ID of a format template. Up to v26.11.1, a plugin gave the path of the file in
/// DataSlideBuilder.TemplatePath instead. An organization rolls out a new version over weeks, and devices with
/// v26.11.1 read only the path. A configuration plugin therefore keeps the path meanwhile, or sets both.
/// </remarks>
public static class FormerSlideTemplatePath
{
    internal const string FORMER_NAME = "DataSlideBuilder.TemplatePath";
    internal const string CURRENT_NAME = "DataSlideBuilder.PreselectedFormatTemplate";
    private const string USER_OVERRIDE_SUFFIX = ".AllowUserOverride";
    private const string FORMAT_TEMPLATES_TABLE = "FORMAT_TEMPLATES";

    private static readonly ILogger LOG = Program.LOGGER_FACTORY.CreateLogger(nameof(FormerSlideTemplatePath));

    /// <summary>
    /// Turns the path of the template, which a configuration plugin sets in the former setting, into the ID of a
    /// format template in the current setting.
    /// </summary>
    /// <remarks>
    /// The format template is the one of the plugin which names the same file. Without one, this method adds a
    /// format template to those of the plugin, named after the file. Its ID follows from the plugin and the path,
    /// so it stays the same each time the plugin starts, and the template goes away with the path, like every
    /// format template the plugin no longer has. The former setting covers its <c>.AllowUserOverride</c>
    /// companion as well. When a plugin sets both settings, as it does while the devices of an organization run
    /// both versions, the current one wins and the former one is left out. A path which cannot be used stays in
    /// the former setting, which AI Studio ignores, as it ignored such a path before. Both tables are replaced by
    /// copies rather than changed, because the dry run and the actual run of a plugin read the same Lua state.
    /// </remarks>
    /// <param name="mainTable">The CONFIG table of the plugin; replaced by a copy when this method adds a format template.</param>
    /// <param name="settingsTable">The SETTINGS table of the plugin; replaced by a copy which sets the current setting only.</param>
    /// <param name="configPluginId">The ID of the plugin.</param>
    /// <param name="pluginName">The name of the plugin, for the log.</param>
    /// <param name="pluginPath">The directory of the plugin, against which a relative path is resolved.</param>
    /// <param name="logHints">Whether to log a hint when the plugin sets the former setting only.</param>
    public static void Resolve(ref LuaTable mainTable, ref LuaTable settingsTable, Guid configPluginId, string pluginName, string pluginPath, bool logHints)
    {
        if (!settingsTable.TryGetValue(FORMER_NAME, out var formerValue))
            return;

        if (settingsTable.TryGetValue(CURRENT_NAME, out _))
        {
            settingsTable = CopyWithCurrentSetting(settingsTable, null);
            return;
        }

        if (!formerValue.TryRead<string>(out var path))
        {
            LOG.LogWarning($"The configuration plugin '{pluginName}' sets '{FORMER_NAME}' to a value which is no path. Ignoring it.");
            return;
        }

        if (!PluginFilePath.TryResolve(path, pluginPath, out var resolvedPath, out var issue))
        {
            LOG.LogWarning($"The configuration plugin '{pluginName}' names the file '{path}' in '{FORMER_NAME}', which cannot be used: {issue}");
            return;
        }

        // An empty path chooses no template, which an organization may lock as well:
        var formatTemplateId = string.Empty;
        if (!string.IsNullOrWhiteSpace(resolvedPath))
        {
            if (!FileTypes.IsAllowedPath(resolvedPath, FileTypes.POWER_POINT_TEMPLATE))
            {
                LOG.LogWarning($"The configuration plugin '{pluginName}' names the file '{path}' in '{FORMER_NAME}', which is no PowerPoint presentation or template. Ignoring it.");
                return;
            }

            formatTemplateId = IdOfFormatTemplateWithFile(mainTable, resolvedPath, pluginPath) ?? string.Empty;
            if (string.IsNullOrWhiteSpace(formatTemplateId))
            {
                formatTemplateId = FormatTemplateIds.OfFormerSlideTemplateOfPlugin(configPluginId, path);
                mainTable = CopyWithFormatTemplate(mainTable, formatTemplateId, NameOfFile(resolvedPath), path);
            }
        }

        settingsTable = CopyWithCurrentSetting(settingsTable, formatTemplateId);
        if (logHints)
            LOG.LogWarning($"The configuration plugin '{pluginName}' sets '{FORMER_NAME}', which AI Studio v26.11.2 replaced with '{CURRENT_NAME}'. That setting takes the ID of a format template from CONFIG[\"{FORMAT_TEMPLATES_TABLE}\"] instead of the path of a file. AI Studio reads the former setting until May 2027. Set both settings until every device runs v26.11.2 or newer, then the new one only.");
    }

    /// <summary>
    /// Finds the format template of the plugin which names a file.
    /// </summary>
    /// <param name="mainTable">The CONFIG table of the plugin.</param>
    /// <param name="resolvedPath">The full path of the file.</param>
    /// <param name="pluginPath">The directory of the plugin.</param>
    /// <returns>The ID of the format template; null when the plugin has none for this file.</returns>
    private static string? IdOfFormatTemplateWithFile(LuaTable mainTable, string resolvedPath, string pluginPath)
    {
        if (!mainTable.TryGetValue(FORMAT_TEMPLATES_TABLE, out var formatTemplatesValue) || !formatTemplatesValue.TryRead<LuaTable>(out var formatTemplatesTable))
            return null;

        for (var i = 1; i <= formatTemplatesTable.ArrayLength; i++)
        {
            if (!formatTemplatesTable[i].TryRead<LuaTable>(out var formatTemplateTable))
                continue;

            if (!formatTemplateTable.TryGetValue("Id", out var idValue) || !idValue.TryRead<string>(out var idText) || !Guid.TryParse(idText, out var id))
                continue;

            if (!formatTemplateTable.TryGetValue("FilePath", out var filePathValue) || !filePathValue.TryRead<string>(out var filePath))
                continue;

            if (PluginFilePath.TryResolve(filePath, pluginPath, out var resolvedFilePath, out _) && FilePathComparer.INSTANCE.Equals(resolvedFilePath, resolvedPath))
                return id.ToString();
        }

        return null;
    }

    /// <summary>
    /// Copies the CONFIG table of a plugin and adds a format template to its format templates.
    /// </summary>
    /// <param name="mainTable">The CONFIG table of the plugin.</param>
    /// <param name="formatTemplateId">The ID of the format template.</param>
    /// <param name="name">The name of the format template.</param>
    /// <param name="path">The path of its file, as the plugin states it.</param>
    /// <returns>A new table, which holds the format templates of the plugin and the added one.</returns>
    private static LuaTable CopyWithFormatTemplate(LuaTable mainTable, string formatTemplateId, string name, string path)
    {
        var formatTemplatesTable = new LuaTable();
        if (mainTable.TryGetValue(FORMAT_TEMPLATES_TABLE, out var formatTemplatesValue) && formatTemplatesValue.TryRead<LuaTable>(out var configuredFormatTemplatesTable))
        {
            for (var i = 1; i <= configuredFormatTemplatesTable.ArrayLength; i++)
                formatTemplatesTable[i] = configuredFormatTemplatesTable[i];
        }

        formatTemplatesTable[formatTemplatesTable.ArrayLength + 1] = new LuaTable
        {
            ["Id"] = formatTemplateId,
            ["Name"] = name,
            ["FilePath"] = path
        };

        var copiedMainTable = new LuaTable();
        var previousKey = LuaValue.Nil;
        while (mainTable.TryGetNext(previousKey, out var pair))
        {
            previousKey = pair.Key;
            copiedMainTable[pair.Key] = pair.Value;
        }

        copiedMainTable[FORMAT_TEMPLATES_TABLE] = formatTemplatesTable;
        return copiedMainTable;
    }

    /// <summary>
    /// Copies the SETTINGS table of a plugin without the former setting and its companion.
    /// </summary>
    /// <param name="settingsTable">The SETTINGS table of the plugin.</param>
    /// <param name="formatTemplateId">The ID for the current setting, which also takes over the companion of the former one unless the plugin sets its own; null to leave both out.</param>
    /// <returns>A new table.</returns>
    private static LuaTable CopyWithCurrentSetting(LuaTable settingsTable, string? formatTemplateId)
    {
        var copiedSettingsTable = new LuaTable();
        var previousKey = LuaValue.Nil;
        while (settingsTable.TryGetNext(previousKey, out var pair))
        {
            previousKey = pair.Key;
            if (!pair.Key.TryRead<string>(out var settingName))
            {
                copiedSettingsTable[pair.Key] = pair.Value;
                continue;
            }

            switch (settingName)
            {
                case FORMER_NAME:
                    if (formatTemplateId is not null)
                        copiedSettingsTable[CURRENT_NAME] = formatTemplateId;

                    break;

                case $"{FORMER_NAME}{USER_OVERRIDE_SUFFIX}":
                    if (formatTemplateId is not null && !settingsTable.TryGetValue($"{CURRENT_NAME}{USER_OVERRIDE_SUFFIX}", out _))
                        copiedSettingsTable[$"{CURRENT_NAME}{USER_OVERRIDE_SUFFIX}"] = pair.Value;

                    break;

                default:
                    copiedSettingsTable[pair.Key] = pair.Value;
                    break;
            }
        }

        return copiedSettingsTable;
    }

    /// <summary>
    /// Names a format template after its file.
    /// </summary>
    private static string NameOfFile(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        return string.IsNullOrWhiteSpace(name) ? Path.GetFileName(path) : name;
    }
}