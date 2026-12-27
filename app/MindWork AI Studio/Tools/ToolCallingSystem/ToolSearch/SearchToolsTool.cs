using System.Text;
using System.Text.Json;

namespace AIStudio.Tools.ToolCallingSystem.ToolSearch;

/// <summary>
/// Lets the model find and load the tools which a request did not bring along right away.
/// </summary>
/// <remarks>
/// The tool calling loop offers it when the selected tools would take too much of the context window, see
/// ToolSearchRules and ToolActivation.HARNESS. It reaches the tools the request may run and no others, so whoever
/// switched a tool off never gets it back this way.<br/><br/>
/// Nobody sees it at work: the user selected the tools, and how the model gets to know them is no news to them. So it
/// has no name or description for the user interface, its calls leave no trace below the answer, and nobody has to
/// confirm them.<br/><br/>
/// A search works the same with every provider. Some have one of their own, but none of them knows the texts AI Studio
/// shows the user, or which tools come along with another one.
/// </remarks>
public sealed class SearchToolsTool : IToolImplementation
{
    private const string QUERY_ARGUMENT = "query";

    /// <summary>
    /// How long a query may be. Enough for the names of dozens of tools.
    /// </summary>
    private const int MAX_QUERY_CHARACTERS = 1_000;

    /// <summary>
    /// How many tools a search without a match lists.
    /// </summary>
    private const int MAX_LISTED_TOOLS = 50;

    /// <summary>
    /// What the tool does. The names of the available tools follow, see ToolSearchDescription.
    /// </summary>
    /// <remarks>
    /// The instructions of a tool reach the model only once the tool is loaded, so the description asks to load a tool
    /// early. That is not enough for a tool whose work the model believes it can do on its own, see
    /// ToolDefinition.RuleBeforeLoading.
    /// </remarks>
    private const string DESCRIPTION = "Load further tools of this chat. Only some of your tools are loaded; the names of all of them are listed below, grouped by collection. Load a tool as soon as it fits the task, even when you could do without it, and before you say that you cannot do something. The result names the tools which were loaded and how to use them, and you can call them right after it. Available tools:";

    public string ImplementationKey => ToolSelectionRules.SEARCH_TOOLS_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.SEARCH_TOOLS_TOOL_ID,
        ImplementationKey = ToolSelectionRules.SEARCH_TOOLS_TOOL_ID,
        Activation = ToolActivation.HARNESS,

        // Without instructions for the system prompt, whose dialog names every tool which has some:
        Function = new()
        {
            Name = ToolSelectionRules.SEARCH_TOOLS_TOOL_ID,
            DescriptionForLLM = DESCRIPTION,
            Parameters = ToolParameterSchemaBuilder.Create()
                .RequiredString(QUERY_ARGUMENT, "The names of the tools to load, separated by commas, or a few words on what you want to do when no name fits.")
                .Build(),
        },
    };

    /// <summary>
    /// Names the tools a search reaches in this request.
    /// </summary>
    /// <returns>The function, or null when there is nothing to find.</returns>
    public ValueTask<ToolFunctionDefinition?> ResolveFunctionAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default) => ValueTask.FromResult(context.SearchableTools.Count is 0
        ? null
        : NameTools(definition, context.SearchableTools));

    /// <summary>
    /// The function with the names of the given tools in its description.
    /// </summary>
    /// <param name="definition">The definition of this tool.</param>
    /// <param name="searchableTools">The tools a search reaches.</param>
    /// <returns>The function as a request offers it.</returns>
    internal static ToolFunctionDefinition NameTools(ToolDefinition definition, IReadOnlyList<ToolSearchEntry> searchableTools) => definition.Function with { DescriptionForLLM = ToolSearchDescription.Build(DESCRIPTION, searchableTools) };

    // The search stays within AI Studio:
    public ToolOutboundData OutboundData => ToolOutboundData.NONE;

    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    /// <inheritdoc />
    /// <remarks>
    /// Describes nothing, since nobody ever confirms a search.
    /// </remarks>
    public ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default) => ValueTask.FromResult<ToolCallDescription?>(null);

    public Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var query = ToolArgumentReader.ReadRequiredString(arguments, QUERY_ARGUMENT);
        if (query.Length > MAX_QUERY_CHARACTERS)
            throw new ArgumentException($"Argument '{QUERY_ARGUMENT}' must be at most {MAX_QUERY_CHARACTERS} characters long, but had {query.Length}.");

        var foundToolIds = new ToolSearchIndex(context.Offer.SearchableTools).Search(query);
        var load = ToolLoad.Prepare(context.Offer, context.ChatThread, foundToolIds);
        return Task.FromResult(new ToolExecutionResult
        {
            TextContent = foundToolIds.Count is 0 ? DescribeAvailableTools(context) : DescribeFoundTools(load),
            LoadedToolIds = load.NewTools.Select(tool => tool.Definition.Id).ToList(),
        });
    }

    private static string DescribeFoundTools(ToolLoad load)
    {
        var text = new StringBuilder();
        if (load.NewTools.Count > 0)
            text.AppendLineLF($"Loaded, and ready to be called: {ToolLoad.ListNames(load.NewTools)}.");

        if (load.KnownTools.Count > 0)
            text.AppendLineLF($"Already loaded before: {ToolLoad.ListNames(load.KnownTools)}.");

        foreach (var blockedTools in load.BlockedTools.GroupBy(blockedTool => blockedTool.Reason, StringComparer.Ordinal))
            text.AppendLineLF($"Not available: {ToolLoad.ListNames(blockedTools.Select(blockedTool => blockedTool.Tool))}. {blockedTools.Key}");

        load.AppendInstructions(text);
        return text.ToString().TrimEnd();
    }

    /// <summary>
    /// Says that nothing matched, and what each available tool does, so that the model can choose one by its name.
    /// </summary>
    private static string DescribeAvailableTools(ToolExecutionContext context)
    {
        var availableTools = context.Offer.SearchableTools
            .Where(entry => context.Offer.Get(entry.ToolId) is { } tool && ToolExecutor.GetBlockReason(tool.Implementation, context.ChatThread) is null)
            .ToList();

        var text = new StringBuilder();
        text.AppendLineLF("No tool matches these words, so none was loaded. The available tools are:");
        foreach (var entry in availableTools.Take(MAX_LISTED_TOOLS))
            text.AppendLineLF($"- `{entry.FunctionName}`: {entry.Summary}");

        if (availableTools.Count > MAX_LISTED_TOOLS)
            text.AppendLineLF($"- and {availableTools.Count - MAX_LISTED_TOOLS} more");

        return text.ToString().TrimEnd();
    }
}