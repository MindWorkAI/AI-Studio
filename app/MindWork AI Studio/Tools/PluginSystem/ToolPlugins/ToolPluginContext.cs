using AIStudio.Tools.ToolCallingSystem;

using Lua;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Builds ctx, the second argument of the Execute function of a tool plugin.
/// </summary>
/// <remarks>
/// ctx holds what a call may know and do beyond its arguments:
/// <list type="bullet">
/// <item>call_id, the ID of the call, and language, the language of the app, such as en-US;</item>
/// <item>settings, the settings of the plugin without a secret: settings.hr_db.server;</item>
/// <item>log.info, log.warn, and log.error, which write a line into the log of AI Studio;</item>
/// <item>refuse(message), which refuses the call: the model and the user read the message.</item>
/// </list>
/// ctx holds nothing of the chat, nothing of the provider, and no secret. Every host function reads its
/// arguments as data, removes the secrets of the call from them, and shortens them. A capability adds a
/// table of its own, for the tools which use its permissions, see ToolPluginCapabilities.Inject.
/// </remarks>
internal static class ToolPluginContext
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ToolPluginContext).Namespace, nameof(ToolPluginContext));

    /// <summary>
    /// Builds ctx for one call.
    /// </summary>
    /// <param name="scope">The scope of the call.</param>
    /// <param name="logger">The logger the lines of the plugin go to.</param>
    /// <returns>The table ctx.</returns>
    public static LuaTable Create(ToolPluginCallScope scope, ILogger logger)
    {
        var settings = new LuaTable();
        foreach (var (connection, fields) in scope.Settings)
        {
            var connectionSettings = new LuaTable();
            foreach (var (field, value) in fields)
                connectionSettings[field] = value;

            settings[connection] = connectionSettings;
        }

        return new LuaTable
        {
            ["call_id"] = scope.CallId,
            ["language"] = scope.Language,
            ["settings"] = settings,
            ["log"] = new LuaTable
            {
                ["info"] = CreateLogFunction(scope, logger, LogLevel.Information),
                ["warn"] = CreateLogFunction(scope, logger, LogLevel.Warning),
                ["error"] = CreateLogFunction(scope, logger, LogLevel.Error),
            },
            ["refuse"] = CreateRefuseFunction(scope),
        };
    }

    /// <summary>
    /// Builds a function which writes one line into the log.
    /// </summary>
    /// <remarks>
    /// A call writes at most MAX_LOG_LINES_PER_CALL lines; the runtime reports the rest at its end.
    /// </remarks>
    private static LuaFunction CreateLogFunction(ToolPluginCallScope scope, ILogger logger, LogLevel level) => new((context, _) =>
    {
        if (!scope.TryCountLogLine())
            return new(0);

        var message = context.ArgumentCount > 0 ? ToolPluginLuaValues.Describe(context.Arguments[0]) : string.Empty;
        logger.Log(level, "[Lua] [Tool plugin] [{PluginName}] [{ToolId}] [{CallId}]: {Message}", scope.PluginName, scope.Tool.Id, scope.CallId, scope.Redactor.RedactAndShorten(message, ToolPluginLimits.MAX_LOG_LINE_LENGTH));
        return new(0);
    });

    /// <summary>
    /// Builds the function refuse, which ends the call as refused.
    /// </summary>
    /// <remarks>
    /// The refusal is recorded in the scope first, so that it counts even when the plugin catches
    /// the error with pcall and goes on.
    /// </remarks>
    private static LuaFunction CreateRefuseFunction(ToolPluginCallScope scope) => new((context, _) =>
    {
        var reason = context.ArgumentCount > 0 && ToolPluginLuaValues.TryReadText(context.Arguments[0], out var text) && !string.IsNullOrWhiteSpace(text)
            ? text.Trim()
            : TB("The tool plugin refused the call without giving a reason.");

        scope.Refuse(reason);
        throw new ToolExecutionBlockedException(scope.RefusalMessage ?? reason);
    });
}