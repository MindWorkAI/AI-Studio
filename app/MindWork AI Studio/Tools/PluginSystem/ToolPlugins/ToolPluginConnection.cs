namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Something a tool plugin connects to, together with the fields users enter for it.
/// </summary>
/// <remarks>
/// The fields belong to the plugin, not to one of its tools: users enter a password once per plugin.
/// A field marked as secret never reaches Lua.
/// </remarks>
/// <param name="Key">The key of the connection in the table CONNECTIONS, e.g., hr_db.</param>
/// <param name="Name">The name users see.</param>
/// <param name="Fields">The fields of the connection, sorted by their keys.</param>
public sealed record ToolPluginConnection(string Key, string Name, IReadOnlyList<ToolPluginConnectionField> Fields);