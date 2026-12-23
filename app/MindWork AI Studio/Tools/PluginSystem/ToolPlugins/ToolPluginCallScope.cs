using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Everything one call of a tool plugin works with, apart from its arguments.
/// </summary>
/// <remarks>
/// The scope lives for one call only. Lua sees part of it through ctx: the ID of the call, the
/// language, and the settings without a secret. The rest stays in C#: the secrets, which a capability
/// puts in where they are needed, the redactor built from them, and the token which ends the call.
/// The capabilities get the scope to see which permissions the tool uses, and to read the secrets.<br/><br/>
/// A refusal is recorded here, whether it comes from ctx.refuse or from a capability. The call then
/// counts as refused, also when the Lua code caught the error with pcall and went on.
/// </remarks>
/// <param name="pluginName">The name of the plugin, for the log.</param>
/// <param name="tool">The tool which is called.</param>
/// <param name="permissions">The permissions the tool uses.</param>
/// <param name="callId">The ID of the call, as the model gave it.</param>
/// <param name="language">The language of the app, such as en-US.</param>
/// <param name="settings">The settings without a secret: per key of a connection, the values of its fields by their keys.</param>
/// <param name="secrets">The secrets, by the names of their settings, such as hr_db.password.</param>
/// <param name="token">Ends the call, when the user stops it or its time is up.</param>
public sealed class ToolPluginCallScope(string pluginName, ToolPluginTool tool, IReadOnlyList<ToolPluginPermission> permissions, string callId, string language, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> settings, IReadOnlyDictionary<string, string> secrets, CancellationToken token)
{
    private int writtenLogLines;

    public string PluginName { get; } = pluginName;

    public ToolPluginTool Tool { get; } = tool;

    public ToolEffect Effect => this.Tool.Effect;

    /// <summary>
    /// The permissions the tool names in Uses, the only ones a capability may act on in this call.
    /// </summary>
    public IReadOnlyList<ToolPluginPermission> Permissions { get; } = permissions;

    public string CallId { get; } = callId;

    public string Language { get; } = language;

    /// <summary>
    /// The settings Lua sees as ctx.settings: per key of a connection, the values of its fields by their keys.
    /// </summary>
    /// <remarks>
    /// Every connection of the plugin is there, also one without any value, so that a plugin can read
    /// ctx.settings.hr_db.server without checking the connection first. A secret is never there.
    /// </remarks>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Settings { get; } = settings;

    /// <summary>
    /// The secrets of the plugin, by the names of their settings, such as hr_db.password.
    /// </summary>
    /// <remarks>
    /// For the capabilities only. Never hand one to Lua.
    /// </remarks>
    public IReadOnlyDictionary<string, string> Secrets { get; } = secrets;

    public SecretRedactor Redactor { get; } = new(secrets.Values);

    public CancellationToken Token { get; } = token;

    /// <summary>
    /// Why the call was refused, or null while it was not.
    /// </summary>
    public string? RefusalMessage { get; private set; }

    /// <summary>
    /// How many log lines the call wanted to write beyond MAX_LOG_LINES_PER_CALL.
    /// </summary>
    public int DroppedLogLines { get; private set; }

    /// <summary>
    /// Builds the scope of a call from the settings of the plugin.
    /// </summary>
    /// <remarks>
    /// The settings are told apart by the connections of the manifest: the fields marked Secret go to
    /// the secrets, the others to the settings Lua sees. A value no field declares is left out.
    /// </remarks>
    /// <param name="pluginName">The name of the plugin, for the log.</param>
    /// <param name="manifest">The manifest of the plugin.</param>
    /// <param name="tool">The tool which is called.</param>
    /// <param name="settingsValues">The settings of the plugin, by their names, secrets included, see ToolExecutionContext.SettingsValues.</param>
    /// <param name="callId">The ID of the call, as the model gave it.</param>
    /// <param name="language">The language of the app, such as en-US.</param>
    /// <param name="token">Ends the call.</param>
    /// <returns>The scope of the call.</returns>
    public static ToolPluginCallScope Create(string pluginName, ToolPluginManifest manifest, ToolPluginTool tool, IReadOnlyDictionary<string, string> settingsValues, string callId, string language, CancellationToken token)
    {
        var settings = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        var secrets = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var connection in manifest.Connections)
        {
            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var field in connection.Fields)
            {
                if (!settingsValues.TryGetValue(field.SettingName, out var value) || string.IsNullOrWhiteSpace(value))
                    continue;

                if (field.IsSecret)
                    secrets[field.SettingName] = value;
                else
                    fields[field.Key] = value;
            }

            settings[connection.Key] = fields;
        }

        return new ToolPluginCallScope(pluginName, tool, manifest.GetUsedPermissions(tool), callId, language, settings, secrets, token);
    }

    /// <summary>
    /// Refuses the call.
    /// </summary>
    /// <remarks>
    /// The first refusal counts. Its message is redacted and shortened, since it reaches the model and the user.
    /// </remarks>
    /// <param name="message">Why the call is refused.</param>
    public void Refuse(string message) => this.RefusalMessage ??= this.Redactor.RedactAndShorten(message, ToolPluginLimits.MAX_MESSAGE_LENGTH);

    /// <summary>
    /// Counts a log line of the call.
    /// </summary>
    /// <returns>True while the call may still write a line; false once it reached MAX_LOG_LINES_PER_CALL.</returns>
    public bool TryCountLogLine()
    {
        if (this.writtenLogLines < ToolPluginLimits.MAX_LOG_LINES_PER_CALL)
        {
            this.writtenLogLines++;
            return true;
        }

        this.DroppedLogLines++;
        return false;
    }
}