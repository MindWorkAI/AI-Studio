namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// One field users enter for a connection of a tool plugin, such as a user name or a password.
/// </summary>
/// <param name="Key">The key of the field in its connection, e.g., password.</param>
/// <param name="SettingName">The name of the setting, the key of the connection and of the field with a dot between them, e.g., hr_db.password.</param>
/// <param name="Title">The title users see.</param>
/// <param name="IsSecret">Whether the field holds a secret, which AI Studio keeps in the keyring and never hands to Lua.</param>
/// <param name="IsRequired">Whether the tools of the plugin need the field.</param>
public sealed record ToolPluginConnectionField(string Key, string SettingName, string Title, bool IsSecret, bool IsRequired);