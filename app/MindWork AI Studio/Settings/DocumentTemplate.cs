using System.Text.Json.Serialization;

using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Rust;

using SharedTools;

using LuaTable = Lua.LuaTable;

namespace AIStudio.Settings;

/// <summary>
/// A template for the documents AI Studio writes, e.g., a Word or a PowerPoint template of an organization.
/// </summary>
/// <remarks>
/// The file stays where the user keeps it, so that a new version of the template takes effect at
/// once. Hence, FilePath is the absolute path of the file, mostly one of the user. A template which a
/// configuration plugin ships lies below the data directory, though, and is stored relative to it,
/// so that a backup of the data directory names it on another computer as well.
/// Which documents a template serves follows from the type of its file, cf. FileTypes.DOCUMENT_TEMPLATE
/// and Serves: a Word template serves the export to Word, a PowerPoint template the Slide Assistant.
/// Further kinds, such as OpenDocument templates, join that filter once something uses them.
/// </remarks>
public record DocumentTemplate(
    uint Num,
    string Id,
    string Name,
    string FilePath,
    bool IsEnterpriseConfiguration = false,
    Guid EnterpriseConfigurationPluginId = default) : ConfigurationBaseObject
{
    //
    // The properties of the parameters, declared again to be settable. The source generation of System.Text.Json
    // sets every init-only property while it creates the object, also one missing in the JSON, so its value from
    // the parameterless constructor would get lost. Keep them first and in the order of the parameters, which is
    // the order they get stored in:
    //
    public override uint Num { get; set; } = Num;
    public override string Id { get; set; } = Id;
    public override string Name { get; set; } = Name;

    [JsonConverter(typeof(DataDirectoryRelativePathConverter))]
    public string FilePath { get; set; } = FilePath;

    public override bool IsEnterpriseConfiguration { get; set; } = IsEnterpriseConfiguration;
    public override Guid EnterpriseConfigurationPluginId { get; set; } = EnterpriseConfigurationPluginId;

    public DocumentTemplate() : this(0, Guid.Empty.ToString(), string.Empty, string.Empty)
    {
    }

    /// <summary>
    /// Returns the name of the document template.
    /// </summary>
    /// <returns>The name of the document template.</returns>
    public override string ToString() => this.Name;

    /// <summary>
    /// Determines whether a document in the given format can be exported into this template.
    /// </summary>
    /// <param name="format">The export format.</param>
    /// <returns>True, when the file of the template is of the kind the format takes.</returns>
    public bool Serves(FileExportFormat format) => format.DocumentTemplateFilter is { } kind && this.Serves(kind);

    /// <summary>
    /// Determines whether the file of this template is of the given kind, e.g., a PowerPoint template.
    /// </summary>
    /// <param name="kind">The kind of template, one of the children of FileTypes.DOCUMENT_TEMPLATE.</param>
    /// <returns>True, when the file of the template is of that kind.</returns>
    public bool Serves(FileTypeFilter kind) => FileTypes.IsAllowedPath(this.FilePath, kind);

    /// <summary>
    /// Reads a document template the way a configuration plugin states it.
    /// </summary>
    /// <remarks>
    /// A relative path names a file the plugin ships, which has to stay inside the plugin directory.
    /// An absolute path, e.g., on a network share, stays as the organization wrote it and is not
    /// looked up here: an import reads a pasted snippet through this method as well, and it must not
    /// reach out to a share before the user agreed.
    /// </remarks>
    /// <param name="idx">The number of the document template in its Lua table, for the log.</param>
    /// <param name="table">The Lua table of the document template.</param>
    /// <param name="configPluginId">The ID of the configuration plugin which states the document template.</param>
    /// <param name="pluginPath">The directory of that plugin, against which a relative path is resolved.</param>
    /// <param name="documentTemplate">The document template, when it could be read.</param>
    /// <returns>True when the document template could be read.</returns>
    public static bool TryParseDocumentTemplateTable(int idx, LuaTable table, Guid configPluginId, string pluginPath, out ConfigurationBaseObject documentTemplate)
    {
        documentTemplate = new DocumentTemplate();
        var logger = Program.LOGGER_FACTORY.CreateLogger<DocumentTemplate>();
        if (!table.TryGetValue("Id", out var idValue) || !idValue.TryRead<string>(out var idText) || !Guid.TryParse(idText, out var id))
        {
            logger.LogWarning("The configured document template {IdxDocumentTemplate} does not contain a valid ID. The ID must be a valid GUID.", idx);
            return false;
        }

        if (!table.TryGetValue("Name", out var nameValue) || !nameValue.TryRead<string>(out var name) || string.IsNullOrWhiteSpace(name))
        {
            logger.LogWarning("The configured document template {IdxDocumentTemplate} does not contain a valid name.", idx);
            return false;
        }

        if (!table.TryGetValue("FilePath", out var filePathValue) || !filePathValue.TryRead<string>(out var filePath) || string.IsNullOrWhiteSpace(filePath))
        {
            logger.LogWarning("The configured document template {IdxDocumentTemplate} does not contain a file path.", idx);
            return false;
        }

        if (!PluginFilePath.TryResolve(filePath, pluginPath, out var resolvedFilePath, out var issue))
        {
            logger.LogWarning("The file path of the configured document template {IdxDocumentTemplate} cannot be used: {Issue}", idx, issue);
            return false;
        }

        if (!FileTypes.IsAllowedPath(resolvedFilePath, FileTypes.DOCUMENT_TEMPLATE))
        {
            logger.LogWarning("The file of the configured document template {IdxDocumentTemplate} is not a supported document template: {FilePath}", idx, resolvedFilePath);
            return false;
        }

        documentTemplate = new DocumentTemplate
        {
            Num = 0, // will be set later by the PluginConfigurationObject
            Id = id.ToString(),
            Name = name,
            FilePath = resolvedFilePath,
            IsEnterpriseConfiguration = true,
            EnterpriseConfigurationPluginId = configPluginId,
        };

        return true;
    }

    /// <summary>
    /// Exports the document template as a Lua configuration section.
    /// </summary>
    /// <remarks>
    /// The path stays as it is, so it has to be readable on every machine which reads the
    /// configuration, e.g., on a network share. Otherwise, the organization ships the file with
    /// its configuration plugin and states its path relative to the plugin.
    /// </remarks>
    /// <returns>A Lua configuration section string.</returns>
    public string ExportAsConfigurationSection()
    {
        return $$"""
                CONFIG["DOCUMENT_TEMPLATES"][#CONFIG["DOCUMENT_TEMPLATES"]+1] = {
                    ["Id"] = "{{Guid.NewGuid().ToString()}}",
                    ["Name"] = {{LuaTools.ToLuaStringLiteral(this.Name)}},
                    ["FilePath"] = {{LuaTools.ToLuaStringLiteral(this.FilePath)}},
                }
                """;
    }
}