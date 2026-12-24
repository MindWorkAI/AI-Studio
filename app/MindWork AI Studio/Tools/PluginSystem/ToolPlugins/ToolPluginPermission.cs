namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Something a tool plugin may reach beyond Lua, such as a database, as the plugin declares it.
/// </summary>
/// <remarks>
/// A plugin declares its permissions, users or their organization consent to exactly these, and the
/// host allows nothing else while a tool runs. Each kind of permission is read by the capability of
/// the host which provides it, into a type of its own derived from this one.
/// </remarks>
/// <param name="Key">The key of the permission in the table PERMISSIONS, e.g., hr_read.</param>
/// <param name="Kind">The kind of the permission, which names the capability of the host.</param>
/// <param name="Justification">Why the plugin needs the permission, in the words of its author.</param>
/// <param name="ConnectionKey">The key of the connection whose settings the permission needs, e.g., hr_db, or null when it needs none.</param>
public abstract record ToolPluginPermission(string Key, string Kind, string Justification, string? ConnectionKey);