using System.Text;

using AIStudio.Tools.ToolCallingSystem.ToolSearch;

namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// Handles the calls of one answer which only load tools: a search, and the call of a tool the model did not know yet.
/// </summary>
/// <remarks>
/// Such a call does nothing for the user. It leaves no trace below the answer, shows no status, asks for no
/// confirmation, and takes nothing from the limits of ToolSelectionRules. Two things still bring every answer to an
/// end: the searches have a limit of their own, and any other call which loads makes the tools left to load fewer.
/// </remarks>
/// <param name="context">The answer.</param>
/// <param name="logger">Notes which tools were loaded, but never what the model searched for.</param>
internal sealed class ToolLoadingCalls(ToolCallingLoopContext context, ILogger logger)
{
    private readonly int maxSearches = context.Policy.MaxToolSearches;
    private IReadOnlyList<RunnableTool> knownTools = [];
    private int searchCount;

    /// <summary>
    /// Whether the model made such a call in this answer.
    /// </summary>
    public bool HasHandledCalls { get; private set; }

    /// <summary>
    /// Notes what the model knew when it made the calls of a round.
    /// </summary>
    /// <remarks>
    /// A round may search for a tool and call it at once. The model wrote that call without having seen the parameters
    /// and the instructions of the tool, so it does not run either.
    /// </remarks>
    public void BeginRound() => this.knownTools = context.Offer.ToolsInContext;

    /// <summary>
    /// Whether a call only loads tools.
    /// </summary>
    /// <remarks>
    /// A tool which may not run by now is not loaded. Its call goes the usual way, which refuses it and tells the user.
    /// </remarks>
    /// <param name="call">The call, valid or not.</param>
    public bool Covers(ToolCallingRequestedCall call)
    {
        // Without a search, the model knew every tool from the beginning:
        if (context.Offer.SearchTool is null || context.Offer.Find(call.ToolName) is not { } tool)
            return false;

        return this.IsSearch(tool) || (!this.IsKnown(tool) && ToolExecutor.GetBlockReason(tool.Implementation, context.ChatThread) is null);
    }

    /// <summary>
    /// Whether a call searches for tools, rather than calling one which was not loaded yet.
    /// </summary>
    /// <param name="call">The call, valid or not.</param>
    public bool IsSearch(ToolCallingRequestedCall call) => context.Offer.Find(call.ToolName) is { } tool && this.IsSearch(tool);

    /// <summary>
    /// Handles a call which only loads tools, and records its result.
    /// </summary>
    /// <param name="adapter">The conversation with the provider.</param>
    /// <param name="call">A call which this class covers.</param>
    /// <param name="token">The cancellation token of the request.</param>
    /// <returns>Whether the call counts to the limit of tool calls after all, because it was one search too many.</returns>
    public async Task<bool> HandleAsync(IToolCallingProviderAdapter adapter, ToolCallingRequestedCall call, CancellationToken token)
    {
        this.HasHandledCalls = true;
        var tool = context.Offer.Find(call.ToolName)!;
        if (!this.IsSearch(tool))
        {
            this.LoadCalledTool(adapter, call, tool);
            return false;
        }

        if (this.searchCount >= this.maxSearches)
        {
            adapter.RecordToolResult(call.CallId, $"This search did not run, because the maximum of {this.maxSearches} tool searches for one answer has been reached. The tools loaded so far stay available.", isError: true);
            return true;
        }

        this.searchCount++;
        if (!call.IsValid)
        {
            adapter.RecordToolResult(call.CallId, context.ToolExecutor.CreateInvalidToolCallResult(call.CallId, order: 0).Content, isError: true);
            return false;
        }

        var outcome = await context.ToolExecutor.ExecuteAsync(call.CallId, call.ToolName, call.ArgumentsJson, context.Offer, context.Provider, context.ChatThread, order: 0, context.ProviderSettings, token: token);
        this.Record(adapter, call, outcome.Content, outcome.LoadedToolIds, outcome.Trace.Status is not ToolInvocationTraceStatus.SUCCESS);
        return false;
    }

    /// <summary>
    /// Loads a tool which the model called by its name before it was loaded, which small models tend to do.
    /// </summary>
    /// <remarks>
    /// The call itself does not run, valid or not: the model could only guess the parameters, and it did not read the
    /// rules of the tool, such as reading a file before replacing it.
    /// </remarks>
    private void LoadCalledTool(IToolCallingProviderAdapter adapter, ToolCallingRequestedCall call, RunnableTool tool)
    {
        var load = ToolLoad.Prepare(context.Offer, context.ChatThread, [tool.Definition.Id]);
        var companions = load.NewTools.Where(newTool => newTool.Definition.Id != tool.Definition.Id).ToList();
        var text = new StringBuilder();
        text.AppendLineLF($"This call did not run, because `{tool.Definition.Function.Name}` was not loaded when you made it. It is loaded now and ready to be called.");
        if (companions.Count > 0)
            text.AppendLineLF($"Loaded along with it: {ToolLoad.ListNames(companions)}.");

        load.AppendInstructions(text);
        this.Record(adapter, call, text.ToString().TrimEnd(), load.NewTools.Select(newTool => newTool.Definition.Id).ToList(), isError: true);
    }

    private void Record(IToolCallingProviderAdapter adapter, ToolCallingRequestedCall call, string content, IReadOnlyList<string> toolIds, bool isError)
    {
        var loadedTools = context.Offer.Load(toolIds);
        if (loadedTools.Count is 0)
        {
            adapter.RecordToolResult(call.CallId, content, isError);
            return;
        }

        var loadedToolIds = loadedTools.Select(loadedTool => loadedTool.Definition.Id).ToList();
        context.ChatThread.RememberLoadedTools(loadedToolIds);
        adapter.RecordLoadedTools(call.CallId, content, loadedTools);
        logger.LogInformation(
            "The model loaded tools. ToolIds=[{ToolIds}], CalledTool={CalledTool}, SearchCount={SearchCount}, ProviderInstanceName={ProviderInstanceName}, ModelId={ModelId}",
            string.Join(", ", loadedToolIds),
            call.ToolName,
            this.searchCount,
            context.ProviderInstanceName,
            context.ModelId);
    }

    private bool IsSearch(RunnableTool tool) => tool.Definition.Id.Equals(context.Offer.SearchTool?.Definition.Id, StringComparison.Ordinal);

    private bool IsKnown(RunnableTool tool) => this.knownTools.Any(knownTool => knownTool.Definition.Id.Equals(tool.Definition.Id, StringComparison.Ordinal));
}