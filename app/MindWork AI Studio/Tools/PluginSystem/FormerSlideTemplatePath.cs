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
/// Version v26.12.1 chooses the template among the document templates, in DataSlideBuilder.PreselectedDocumentTemplate,
/// which takes the ID of a document template. Up to v26.11.1, a plugin gave the path of the file in
/// DataSlideBuilder.TemplatePath instead. An organization rolls out a new version over weeks, and devices with
/// v26.11.1 read only the path. A configuration plugin therefore keeps the path meanwhile, or sets both.
/// </remarks>
public static class FormerSlideTemplatePath
{
    internal const string FORMER_NAME = "DataSlideBuilder.TemplatePath";
    internal const string CURRENT_NAME = "DataSlideBuilder.PreselectedDocumentTemplate";
    private const string USER_OVERRIDE_SUFFIX = ".AllowUserOverride";
    private const string DOCUMENT_TEMPLATES_TABLE = "DOCUMENT_TEMPLATES";

    private static readonly ILogger LOG = Program.LOGGER_FACTORY.CreateLogger(nameof(FormerSlideTemplatePath));

    /// <summary>
    /// Turns the path of the template, which a configuration plugin sets in the former setting, into the ID of a
    /// document template in the current setting.
    /// </summary>
    /// <remarks>
    /// The document template is the one of the plugin which names the same file. Without one, this method adds a
    /// document template to those of the plugin, named after the file. Its ID follows from the plugin and the path,
    /// so it stays the same each time the plugin starts, and the template goes away with the path, like every
    /// document template the plugin no longer has. The current setting is always a default which users can
    /// change, so the <c>.AllowUserOverride</c> companion of the former one is left out. When a plugin sets both
    /// settings, as it does while the devices of an organization run both versions, the current one wins and
    /// the former one is left out. A path which cannot be used stays in
    /// the former setting, which AI Studio ignores, as it ignored such a path before. Both tables are replaced by
    /// copies rather than changed, because the dry run and the actual run of a plugin read the same Lua state.
    /// </remarks>
    /// <param name="mainTable">The CONFIG table of the plugin; replaced by a copy when this method adds a document template.</param>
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

        // An empty path chooses no template, which an organization may preset as well:
        var documentTemplateId = string.Empty;
        if (!string.IsNullOrWhiteSpace(resolvedPath))
        {
            if (!FileTypes.IsAllowedPath(resolvedPath, FileTypes.POWER_POINT_TEMPLATE))
            {
                LOG.LogWarning($"The configuration plugin '{pluginName}' names the file '{path}' in '{FORMER_NAME}', which is no PowerPoint presentation or template. Ignoring it.");
                return;
            }

            documentTemplateId = IdOfDocumentTemplateWithFile(mainTable, resolvedPath, pluginPath) ?? string.Empty;
            if (string.IsNullOrWhiteSpace(documentTemplateId))
            {
                documentTemplateId = DocumentTemplateIds.OfFormerSlideTemplateOfPlugin(configPluginId, path);
                mainTable = CopyWithDocumentTemplate(mainTable, documentTemplateId, NameOfFile(resolvedPath), path);
            }
        }

        settingsTable = CopyWithCurrentSetting(settingsTable, documentTemplateId);
        if (logHints)
            LOG.LogWarning($"The configuration plugin '{pluginName}' sets '{FORMER_NAME}', which AI Studio v26.12.1 replaced with '{CURRENT_NAME}'. That setting takes the ID of a document template from CONFIG[\"{DOCUMENT_TEMPLATES_TABLE}\"] instead of the path of a file. AI Studio reads the former setting until May 2027. Set both settings until every device runs v26.12.1 or newer, then the new one only.");
    }

    /// <summary>
    /// Finds the document template of the plugin which names a file.
    /// </summary>
    /// <param name="mainTable">The CONFIG table of the plugin.</param>
    /// <param name="resolvedPath">The full path of the file.</param>
    /// <param name="pluginPath">The directory of the plugin.</param>
    /// <returns>The ID of the document template; null when the plugin has none for this file.</returns>
    private static string? IdOfDocumentTemplateWithFile(LuaTable mainTable, string resolvedPath, string pluginPath)
    {
        if (!mainTable.TryGetValue(DOCUMENT_TEMPLATES_TABLE, out var documentTemplatesValue) || !documentTemplatesValue.TryRead<LuaTable>(out var documentTemplatesTable))
            return null;

        for (var i = 1; i <= documentTemplatesTable.ArrayLength; i++)
        {
            if (!documentTemplatesTable[i].TryRead<LuaTable>(out var documentTemplateTable))
                continue;

            if (!documentTemplateTable.TryGetValue("Id", out var idValue) || !idValue.TryRead<string>(out var idText) || !Guid.TryParse(idText, out var id))
                continue;

            if (!documentTemplateTable.TryGetValue("FilePath", out var filePathValue) || !filePathValue.TryRead<string>(out var filePath))
                continue;

            if (PluginFilePath.TryResolve(filePath, pluginPath, out var resolvedFilePath, out _) && FilePathComparer.INSTANCE.Equals(resolvedFilePath, resolvedPath))
                return id.ToString();
        }

        return null;
    }

    /// <summary>
    /// Copies the CONFIG table of a plugin and adds a document template to its document templates.
    /// </summary>
    /// <param name="mainTable">The CONFIG table of the plugin.</param>
    /// <param name="documentTemplateId">The ID of the document template.</param>
    /// <param name="name">The name of the document template.</param>
    /// <param name="path">The path of its file, as the plugin states it.</param>
    /// <returns>A new table, which holds the document templates of the plugin and the added one.</returns>
    private static LuaTable CopyWithDocumentTemplate(LuaTable mainTable, string documentTemplateId, string name, string path)
    {
        var documentTemplatesTable = new LuaTable();
        if (mainTable.TryGetValue(DOCUMENT_TEMPLATES_TABLE, out var documentTemplatesValue) && documentTemplatesValue.TryRead<LuaTable>(out var configuredDocumentTemplatesTable))
        {
            for (var i = 1; i <= configuredDocumentTemplatesTable.ArrayLength; i++)
                documentTemplatesTable[i] = configuredDocumentTemplatesTable[i];
        }

        documentTemplatesTable[documentTemplatesTable.ArrayLength + 1] = new LuaTable
        {
            ["Id"] = documentTemplateId,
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

        copiedMainTable[DOCUMENT_TEMPLATES_TABLE] = documentTemplatesTable;
        return copiedMainTable;
    }

    /// <summary>
    /// Copies the SETTINGS table of a plugin without the former setting and its companion.
    /// </summary>
    /// <param name="settingsTable">The SETTINGS table of the plugin.</param>
    /// <param name="documentTemplateId">The ID for the current setting; null to leave it out.</param>
    /// <returns>A new table.</returns>
    private static LuaTable CopyWithCurrentSetting(LuaTable settingsTable, string? documentTemplateId)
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
                    if (documentTemplateId is not null)
                        copiedSettingsTable[CURRENT_NAME] = documentTemplateId;

                    break;

                case $"{FORMER_NAME}{USER_OVERRIDE_SUFFIX}":
                    break;

                default:
                    copiedSettingsTable[pair.Key] = pair.Value;
                    break;
            }
        }

        return copiedSettingsTable;
    }

    /// <summary>
    /// Names a document template after its file.
    /// </summary>
    private static string NameOfFile(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        return string.IsNullOrWhiteSpace(name) ? Path.GetFileName(path) : name;
    }
}