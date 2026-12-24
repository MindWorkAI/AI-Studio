using System.Text.Json;

using AIStudio.Tools.ToolCallingSystem;

using Lua;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Runs the calls of the tools of tool plugins.
/// </summary>
/// <remarks>
/// Every call gets a Lua runtime of its own, built from the snapshot of the plugin with the same
/// libraries and locks as every plugin, see PluginFactory.CreateLuaStateWith. The code of the plugin
/// runs anew, then the Execute function of the tool with the arguments and ctx, see ToolPluginContext.
/// A shared runtime would not be thread-safe, would line all chats up behind one slow call, and would
/// carry globals from one chat into another with another data security.<br/><br/>
/// The runtime has no time limit of its own. The executor ends a call through its token once the
/// time of the tool is up, see IToolImplementation.ExecutionTimeout, and the Lua runtime gives up on
/// that token even inside a loop. Lua computes on the thread which calls it until it awaits a host
/// function, so every call runs on the thread pool: the executor then stops waiting in time, whatever
/// the Lua code does.<br/><br/>
/// The arguments are checked against the schema of the tool before any Lua runs. What leaves a call,
/// its result as well as its errors and refusals, is free of the secrets of the call, see
/// SecretRedactor.
/// </remarks>
/// <param name="capabilities">The capabilities which add their functions to ctx.</param>
/// <param name="logger">The logger of the runtime, which the log lines of the plugins go to as well.</param>
public sealed class ToolPluginRuntime(ToolPluginCapabilities capabilities, ILogger<ToolPluginRuntime> logger)
{
    /// <summary>
    /// Runs one call of a tool.
    /// </summary>
    /// <remarks>
    /// Throws an ArgumentException with the refusal for the model when the arguments do not fit the
    /// schema of the tool; a ToolExecutionBlockedException when the plugin refused the call; a
    /// ToolPluginExecutionException when the plugin failed or returned something which breaks the
    /// contract; and an OperationCanceledException when the token of the scope ended the call.
    /// </remarks>
    /// <param name="snapshot">The snapshot of the code of the plugin.</param>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="scope">The scope of the call, with the tool and the token.</param>
    /// <returns>The result for the model.</returns>
    public async Task<ToolExecutionResult> ExecuteAsync(PluginCodeSnapshot snapshot, JsonElement arguments, ToolPluginCallScope scope)
    {
        ToolArgumentSchemaValidator.Validate(arguments, scope.Tool.Parameters.Schema);
        return await Task.Run(() => this.RunAsync(snapshot, arguments, scope), scope.Token);
    }

    private async Task<ToolExecutionResult> RunAsync(PluginCodeSnapshot snapshot, JsonElement arguments, ToolPluginCallScope scope)
    {
        var token = scope.Token;
        using var state = PluginFactory.CreateLuaStateWith(new SnapshotModuleLoader(snapshot));
        try
        {
            await state.DoStringAsync(snapshot.MainCode, cancellationToken: token);
            var execute = FindExecute(state, scope);

            // Only now, so the top-level code of the plugin ran without any capability:
            var ctx = ToolPluginContext.Create(scope, logger);
            capabilities.Inject(ctx, scope);

            // A model may pass null instead of an empty object, but Lua always gets a table:
            var args = arguments.ValueKind is JsonValueKind.Object ? ToolPluginLuaJson.ToLua(arguments) : new LuaTable();
            var results = await state.CallAsync(execute, [args, ctx], token);
            if (scope.RefusalMessage is { } refusal)
                throw new ToolExecutionBlockedException(refusal);

            return ToolPluginResultReader.Read(results, scope.Redactor);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception) when (scope.RefusalMessage is { } refusal)
        {
            logger.LogInformation("A tool plugin refused a call. PluginName={PluginName}, ToolId={ToolId}, CallId={CallId}, Reason={Reason}", scope.PluginName, scope.Tool.Id, scope.CallId, scope.Redactor.ToLogLine(refusal));
            throw new ToolExecutionBlockedException(refusal);
        }
        catch (ToolPluginExecutionException exception)
        {
            logger.LogWarning("A tool plugin broke its contract. PluginName={PluginName}, ToolId={ToolId}, CallId={CallId}, Reason={Reason}", scope.PluginName, scope.Tool.Id, scope.CallId, scope.Redactor.ToLogLine(exception.Message));
            throw;
        }
        catch (Exception exception) when (exception is LuaRuntimeException or LuaParseException)
        {
            logger.LogWarning("A tool plugin failed. PluginName={PluginName}, ToolId={ToolId}, CallId={CallId}, Reason={Reason}", scope.PluginName, scope.Tool.Id, scope.CallId, scope.Redactor.ToLogLine(exception.Message));
            throw ToolPluginExecutionException.Of($"The tool plugin failed: {exception.Message}", scope.Redactor);
        }
        catch (Exception exception)
        {
            // An exception of the host, e.g., of the Lua runtime itself. Its message may name a secret
            // as well, and the model has no use for it:
            logger.LogWarning("A tool plugin failed because of an exception in AI Studio. PluginName={PluginName}, ToolId={ToolId}, CallId={CallId}, ExceptionType={ExceptionType}, Reason={Reason}", scope.PluginName, scope.Tool.Id, scope.CallId, exception.GetType().Name, scope.Redactor.ToLogLine(exception.Message));
            throw new ToolPluginExecutionException("The tool plugin failed for a reason within AI Studio. Its log names the reason.");
        }
        finally
        {
            if (scope.DroppedLogLines > 0)
                logger.LogWarning("A tool plugin wanted to write more log lines in one call than allowed; they were left out. PluginName={PluginName}, ToolId={ToolId}, CallId={CallId}, MaxLines={MaxLines}, DroppedLines={DroppedLines}", scope.PluginName, scope.Tool.Id, scope.CallId, ToolPluginLimits.MAX_LOG_LINES_PER_CALL, scope.DroppedLogLines);
        }
    }

    /// <summary>
    /// Finds the Execute function of the tool in the runtime of the call.
    /// </summary>
    /// <remarks>
    /// The manifest was read from the same snapshot, so the function is there, unless the code of the
    /// plugin builds its tables differently from run to run.
    /// </remarks>
    private static LuaFunction FindExecute(LuaState state, ToolPluginCallScope scope)
    {
        if (state.Environment["TOOLS"].TryRead<LuaTable>(out var tools)
            && tools[scope.Tool.Key].TryRead<LuaTable>(out var tool)
            && tool["Execute"].TryRead<LuaFunction>(out var execute))
            return execute;

        throw ToolPluginExecutionException.Of($"The tool plugin has no function TOOLS.{scope.Tool.Key}.Execute in this call, although it had one when it was loaded.", scope.Redactor);
    }
}