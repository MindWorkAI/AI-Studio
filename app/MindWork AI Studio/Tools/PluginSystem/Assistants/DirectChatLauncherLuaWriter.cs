using System.Text;
using System.Text.RegularExpressions;

using SharedTools;

namespace AIStudio.Tools.PluginSystem.Assistants;

/// <summary>
/// Writes the complete plugin.lua of a direct chat launcher from its metadata and the settings a
/// user chose.
/// </summary>
/// <remarks>
/// <para>
/// A launcher needs no LLM to be changed: it has no system prompt, no UI, and no prompt builder.
/// The plugin loader stops reading those fields as soon as a launch behavior is present, so a
/// launcher is fully described by its top-level metadata plus a flat ASSISTANT table. That makes a
/// canonical rewrite lossless in behavior, which is what this writer produces.
/// </para>
/// <para>
/// It is not lossless in text: comments, formatting, and anything the file carries beyond that
/// shape are gone afterward. Callers must therefore check both CanRewrite and IsCanonicalSource
/// before offering the mechanical editing path, and fall back to the code editor or the AI revision
/// otherwise.
/// </para>
/// </remarks>
public static partial class DirectChatLauncherLuaWriter
{
    private const string PLUGIN_FILE_NAME = "plugin.lua";

    //
    // The plugin loader rejects empty authors, categories, and target groups. A plugin that is
    // running should have all of them, but a defective one must not turn into a file that cannot be
    // loaded back, hence these fallbacks. They mirror what the Assistant Builder generates.
    //
    private const string FALLBACK_AUTHOR = "MindWork AI - Assistant Builder";
    private const string FALLBACK_SUPPORT_CONTACT = "mailto:info@mindwork.ai";
    private const string FALLBACK_SOURCE_URL = "https://github.com/MindWorkAI/AI-Studio";
    private const string FALLBACK_CATEGORY = nameof(PluginCategory.COMMON);
    private const string FALLBACK_TARGET_GROUP = nameof(PluginTargetGroup.EVERYONE);

    /// <summary>
    /// Whether this plugin is a locally managed launcher whose settings a user may edit at all.
    /// This check reads no files, so it is safe to call while rendering.
    /// </summary>
    public static bool CanRewrite(PluginAssistants plugin) =>
        plugin is { StartsChatDirectly: true, IsInternal: false, IsManagedByConfigServer: false } &&
        !string.IsNullOrWhiteSpace(plugin.PluginPath);

    /// <summary>
    /// Whether the current plugin.lua holds nothing a canonical rewrite would throw away.
    /// </summary>
    /// <param name="currentLua">The current plugin.lua content.</param>
    public static bool IsCanonicalSource(string currentLua) => !string.IsNullOrWhiteSpace(currentLua) && !NonCanonicalContent().IsMatch(currentLua);

    /// <summary>
    /// Whether the plugin directory holds a single plugin.lua and no companion Lua files.
    /// This one touches the file system, so keep it out of render paths.
    /// </summary>
    public static bool HasCompanionLuaFiles(PluginAssistants plugin) =>
        plugin.ReadAllLuaFiles().Keys.Any(relativePath => !string.Equals(relativePath, PLUGIN_FILE_NAME, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Writes the complete plugin.lua for an installed launcher whose settings changed.
    /// </summary>
    /// <remarks>
    /// All metadata is carried over except the time of the last change: changing the settings
    /// changes the plugin, so that time becomes now.
    /// </remarks>
    /// <param name="plugin">The installed launcher whose metadata is carried over.</param>
    /// <param name="definition">The name, title, description, and chat settings the user chose.</param>
    /// <returns>The plugin.lua content, ready to be validated and written.</returns>
    public static string Write(PluginAssistants plugin, DirectChatLauncherDefinition definition) =>
        Write(DirectChatLauncherPluginMetadata.FromPlugin(plugin) with { LastChanged = DateTimeOffset.UtcNow }, definition);

    /// <summary>
    /// Writes the complete plugin.lua for a launcher.
    /// </summary>
    /// <remarks>
    /// A launcher is fully described by its metadata plus a flat ASSISTANT table, so this is the
    /// whole file rather than a starting point. The Assistant Builder uses that: for a launcher it
    /// asks a model for the texts only and writes the file itself, because there is nothing left
    /// for a model to decide.
    /// </remarks>
    /// <param name="plugin">The metadata of the launcher, either carried over or newly chosen.</param>
    /// <param name="definition">The name, title, description, and chat settings the user chose.</param>
    /// <returns>The plugin.lua content, ready to be validated and written.</returns>
    public static string Write(DirectChatLauncherPluginMetadata plugin, DirectChatLauncherDefinition definition)
    {
        var builder = new StringBuilder();

        builder.AppendLineLF("--[[");
        builder.AppendLineLF("  This direct chat launcher is maintained by AI Studio: its settings dialog rewrites this");
        builder.AppendLineLF("  file as a whole. Editing it by hand works, but the next change made through the dialog");
        builder.AppendLineLF("  replaces everything below, including comments and formatting.");
        builder.AppendLineLF("]]");
        builder.AppendLineLF();

        builder.AppendLineLF("-- The ID for this plugin:");
        builder.AppendLineLF($"ID = \"{plugin.Id}\"");
        builder.AppendLineLF();

        builder.AppendLineLF("-- The name of the plugin:");
        builder.AppendLineLF($"NAME = \"{Escape(definition.PluginName)}\"");
        builder.AppendLineLF();

        builder.AppendLineLF("-- The description of the plugin:");
        builder.AppendLineLF($"DESCRIPTION = \"{Escape(definition.Description)}\"");
        builder.AppendLineLF();

        builder.AppendLineLF("-- The version of the plugin:");
        builder.AppendLineLF($"VERSION = \"{plugin.Version}\"");
        builder.AppendLineLF();

        if (plugin.LastChanged is { } lastChanged)
        {
            builder.AppendLineLF("-- When this plugin was last changed, in UTC, formatted as YYYY-MM-DDTHH:MM:SSZ. Optional.");
            builder.AppendLineLF($"LAST_CHANGED = \"{PluginBase.FormatLastChanged(lastChanged)}\"");
            builder.AppendLineLF();
        }

        builder.AppendLineLF("-- The type of the plugin:");
        builder.AppendLineLF($"TYPE = \"{nameof(PluginType.ASSISTANT)}\"");
        builder.AppendLineLF();

        builder.AppendLineLF("-- The authors of the plugin:");
        builder.AppendLineLF($"AUTHORS = {WriteStringList(plugin.Authors, FALLBACK_AUTHOR)}");
        builder.AppendLineLF();

        builder.AppendLineLF("-- The support contact for the plugin:");
        builder.AppendLineLF($"SUPPORT_CONTACT = \"{Escape(ValueOrFallback(plugin.SupportContact, FALLBACK_SUPPORT_CONTACT))}\"");
        builder.AppendLineLF();

        builder.AppendLineLF("-- The source URL for the plugin:");
        builder.AppendLineLF($"SOURCE_URL = \"{Escape(ValueOrFallback(plugin.SourceURL, FALLBACK_SOURCE_URL))}\"");
        builder.AppendLineLF();

        //
        // CUSTOM needs its names, and the loader refuses it without them. A defective launcher which
        // lost its names thus keeps its other categories, or falls back like any other:
        //
        var customCategories = plugin.CustomCategories.Where(name => !string.IsNullOrWhiteSpace(name)).ToList();
        var categories = customCategories.Count > 0 ? plugin.Categories : plugin.Categories.Where(category => category is not PluginCategory.CUSTOM).ToList();
        builder.AppendLineLF("-- The categories for the plugin:");
        builder.AppendLineLF($"CATEGORIES = {WriteEnumList(categories, FALLBACK_CATEGORY)}");
        builder.AppendLineLF();

        if (customCategories.Count > 0 && categories.Contains(PluginCategory.CUSTOM))
        {
            builder.AppendLineLF("-- The names of the custom categories for the plugin:");
            builder.AppendLineLF($"CUSTOM_CATEGORIES = {WriteStringList(customCategories, string.Empty)}");
            builder.AppendLineLF();
        }

        builder.AppendLineLF("-- The target groups for the plugin:");
        builder.AppendLineLF($"TARGET_GROUPS = {WriteEnumList(plugin.TargetGroups, FALLBACK_TARGET_GROUP)}");
        builder.AppendLineLF();

        builder.AppendLineLF("-- The flag for whether the plugin is maintained:");
        builder.AppendLineLF($"IS_MAINTAINED = {WriteBoolean(plugin.IsMaintained)}");
        builder.AppendLineLF();

        builder.AppendLineLF("-- When the plugin is deprecated, this message will be shown to users:");
        builder.AppendLineLF($"DEPRECATION_MESSAGE = \"{Escape(plugin.DeprecationMessage)}\"");
        builder.AppendLineLF();

        builder.AppendLineLF("-- Enterprise-managed assistants cannot be revised with AI. Keep false for locally managed plugins:");
        builder.AppendLineLF("DEPLOYED_USING_CONFIG_SERVER = false");
        builder.AppendLineLF();

        //
        // This metadata marks assistants the Builder created and must not appear on manually
        // authored plugins, so it is carried over rather than always written:
        //
        if (plugin.IsAssistantBuilderGenerated)
        {
            builder.AppendLineLF("-- This assistant was created by the AI Studio Assistant Builder:");
            builder.AppendLineLF("AI_STUDIO_ASSISTANT_BUILDER = {Generated = true, SchemaVersion = 1}");
            builder.AppendLineLF();
        }

        builder.AppendLineLF("-- The tile opens a chat directly, hence it needs no system prompt, no submit text, and no UI:");
        builder.AppendLineLF("ASSISTANT = {");
        builder.AppendLineLF($"    [\"Title\"] = \"{Escape(definition.Title)}\",");
        builder.AppendLineLF($"    [\"Description\"] = \"{Escape(definition.Description)}\",");
        //
        // The behavior follows from the workspace rather than being tracked next to it. A launcher
        // without one has no name to write, and the plugin loader rejects a WorkspaceName there, so
        // the field is left out the same way the optional IDs below are:
        //
        if (definition.Launch.OpensTemporaryChat)
            builder.AppendLineLF($"    [\"LaunchBehavior\"] = \"{nameof(AssistantPluginLaunchBehavior.OPEN_TEMPORARY_CHAT)}\",");
        else
        {
            builder.AppendLineLF($"    [\"LaunchBehavior\"] = \"{nameof(AssistantPluginLaunchBehavior.OPEN_WORKSPACE_CHAT_BY_NAME)}\",");
            builder.AppendLineLF($"    [\"WorkspaceName\"] = \"{Escape(definition.Launch.WorkspaceName.Trim())}\",");
        }

        //
        // Omitted IDs mean "use the chat defaults", while an empty GUID explicitly selects no
        // profile or no chat template. An empty provider GUID has no such meaning and is invalid:
        //
        if (definition.Launch.ProviderId is { } providerId && providerId != Guid.Empty)
            builder.AppendLineLF($"    [\"ProviderId\"] = \"{providerId}\",");

        if (definition.Launch.ProfileId is { } profileId)
            builder.AppendLineLF($"    [\"ProfileId\"] = \"{profileId}\",");

        if (definition.Launch.ChatTemplateId is { } chatTemplateId)
            builder.AppendLineLF($"    [\"ChatTemplateId\"] = \"{chatTemplateId}\",");

        if (definition.Launch.DataSourceIds is { Count: > 0 } dataSourceIds)
        {
            builder.AppendLineLF("    [\"DataSourceIds\"] = {");
            foreach (var dataSourceId in dataSourceIds)
                builder.AppendLineLF($"        \"{dataSourceId}\",");

            builder.AppendLineLF("    },");
        }

        if (definition.Launch.ToolIds is { Count: > 0 } toolIds)
        {
            builder.AppendLineLF("    [\"ToolIds\"] = {");
            foreach (var toolId in toolIds)
                builder.AppendLineLF($"        {LuaTools.ToLuaStringLiteral(toolId)},");

            builder.AppendLineLF("    },");
        }

        builder.Append('}');
        return builder.ToString();
    }

    private static string WriteStringList(IReadOnlyList<string> values, string fallback)
    {
        var usableValues = values.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()).ToArray();
        if (usableValues.Length == 0)
            usableValues = [fallback];

        return $"{{{string.Join(", ", usableValues.Select(value => $"\"{Escape(value)}\""))}}}";
    }

    private static string WriteEnumList<T>(IReadOnlyList<T> values, string fallback) where T : struct, Enum
    {
        var names = values.Select(value => Enum.GetName(value) ?? string.Empty).Where(name => !string.IsNullOrWhiteSpace(name)).ToArray();
        if (names.Length == 0)
            names = [fallback];

        return $"{{{string.Join(", ", names.Select(name => $"\"{name}\""))}}}";
    }

    private static string WriteBoolean(bool value) => value ? "true" : "false";

    private static string ValueOrFallback(string value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    //
    // Titles, descriptions, and workspace names are free text. Lua has no raw newlines inside
    // quoted strings, so everything that would break out of one is escaped. The backslash must come
    // first, otherwise the escapes added afterwards would be escaped again:
    //
    private static string Escape(string value) => value
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("\"", "\\\"", StringComparison.Ordinal)
        .Replace("\r", "\\r", StringComparison.Ordinal)
        .Replace("\n", "\\n", StringComparison.Ordinal)
        .Replace("\t", "\\t", StringComparison.Ordinal);

    /// <summary>
    /// What a canonical rewrite would drop: an inline icon or a companion file.
    /// </summary>
    /// <remarks>
    /// Neither is recoverable from the loaded plugin: the icon is kept as a data URL, and companion
    /// files are pulled in by Lua itself.
    /// </remarks>
    [GeneratedRegex(@"\bICON_SVG\b|\brequire\s*\(", RegexOptions.CultureInvariant)]
    private static partial Regex NonCanonicalContent();
}