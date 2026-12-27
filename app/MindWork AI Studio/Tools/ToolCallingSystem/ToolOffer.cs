using AIStudio.Tools.ToolCallingSystem.ToolSearch;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// The tools of one answer: which ones the model may call, and which of these it knows already.
/// </summary>
/// <remarks>
/// Usually, the model gets every tool with the first request. When their definitions would take too much of its context
/// window, it gets a search instead, and a tool joins once the search found it, see DeferredTools. Every tool passed
/// all checks of ToolRegistry, whether the model knows it already or not, so a rule about another tool asks for Tools,
/// and only whoever measures the context window asks for ToolsInContext.<br/><br/>
/// Belongs to one answer, whose loop loads the tools one call after another. What a list holds never changes; loading
/// replaces the list.
/// </remarks>
public sealed class ToolOffer
{
    /// <summary>
    /// The offer of a request without tools.
    /// </summary>
    public static readonly ToolOffer EMPTY = new([], null, [], [], []);

    private ToolOffer(IReadOnlyList<RunnableTool> tools, RunnableTool? searchTool, IReadOnlyList<RunnableTool> toolsAtStart, IReadOnlyList<RunnableTool> deferredTools, IReadOnlyList<ToolSearchEntry> searchableTools)
    {
        this.Tools = tools;
        this.SearchTool = searchTool;
        this.ToolsAtStart = toolsAtStart;
        this.DeferredTools = deferredTools;
        this.ToolsInContext = toolsAtStart;
        this.SearchableTools = searchableTools;
    }

    /// <summary>
    /// Offers every tool right away.
    /// </summary>
    /// <param name="tools">The tools of the request.</param>
    /// <returns>The offer.</returns>
    public static ToolOffer Direct(IReadOnlyList<RunnableTool> tools) => new(tools, null, tools, [], []);

    /// <summary>
    /// Offers some tools right away, and a search for the others.
    /// </summary>
    /// <param name="searchTool">The search.</param>
    /// <param name="directTools">The tools the model gets with the first request.</param>
    /// <param name="deferredTools">The tools the model has to find first.</param>
    /// <param name="searchableTools">What the search knows about the tools it reaches, loaded or not.</param>
    /// <returns>The offer.</returns>
    public static ToolOffer WithSearch(RunnableTool searchTool, IReadOnlyList<RunnableTool> directTools, IReadOnlyList<RunnableTool> deferredTools, IReadOnlyList<ToolSearchEntry> searchableTools) => new([..directTools, ..deferredTools], searchTool, [searchTool, ..directTools], deferredTools, searchableTools);

    /// <summary>
    /// Every tool the model may call in this answer, whether it knows the tool already or has to find it first. Without the search.
    /// </summary>
    public IReadOnlyList<RunnableTool> Tools { get; }

    /// <summary>
    /// The search for the deferred tools, or null when the model got every tool right away.
    /// </summary>
    public RunnableTool? SearchTool { get; }

    /// <summary>
    /// What the search knows about the tools it reaches. Holds the loaded ones as well, but none which offers itself.
    /// </summary>
    public IReadOnlyList<ToolSearchEntry> SearchableTools { get; }

    /// <summary>
    /// What the model gets with the first request: the search, when there is one, and the tools it may call right away.
    /// </summary>
    public IReadOnlyList<RunnableTool> ToolsAtStart { get; }

    /// <summary>
    /// The tools the model does not get with the first request. Stays the same when some of them are loaded.
    /// </summary>
    public IReadOnlyList<RunnableTool> DeferredTools { get; }

    /// <summary>
    /// What the model knows by now: what it got with the first request, and every tool loaded since.
    /// </summary>
    public IReadOnlyList<RunnableTool> ToolsInContext { get; private set; }

    /// <summary>
    /// Whether the request offers no tool at all.
    /// </summary>
    public bool IsEmpty => this.Tools.Count is 0;

    /// <summary>
    /// Finds the tool which a call names, whether the model knows the tool already or not.
    /// </summary>
    /// <param name="functionName">The name in the call.</param>
    /// <returns>The tool, the search included, or null when this answer does not offer it.</returns>
    public RunnableTool? Find(string functionName) => this.SearchTool is not null && this.SearchTool.Definition.Function.Name.Equals(functionName, StringComparison.Ordinal)
        ? this.SearchTool
        : this.Tools.FirstOrDefault(tool => tool.Definition.Function.Name.Equals(functionName, StringComparison.Ordinal));

    /// <summary>
    /// The tool with this ID, whether the model knows it already or not, or null when this answer does not offer it.
    /// </summary>
    /// <param name="toolId">The ID of the tool.</param>
    public RunnableTool? Get(string toolId) => this.Tools.FirstOrDefault(tool => tool.Definition.Id.Equals(toolId, StringComparison.Ordinal));

    /// <summary>
    /// Whether the model knows a tool by now.
    /// </summary>
    /// <param name="toolId">The ID of the tool.</param>
    public bool IsInContext(string toolId) => this.ToolsInContext.Any(tool => tool.Definition.Id.Equals(toolId, StringComparison.Ordinal));

    /// <summary>
    /// Notes that the model learns about deferred tools from now on.
    /// </summary>
    /// <param name="toolIds">The IDs of the tools. An ID which is no deferred tool is ignored, and so is one which was loaded before.</param>
    /// <returns>The tools which the model did not know before, in the order of the IDs.</returns>
    public IReadOnlyList<RunnableTool> Load(IEnumerable<string> toolIds)
    {
        var loadedTools = toolIds
            .Distinct(StringComparer.Ordinal)
            .Where(toolId => !this.IsInContext(toolId))
            .Select(toolId => this.DeferredTools.FirstOrDefault(tool => tool.Definition.Id.Equals(toolId, StringComparison.Ordinal)))
            .OfType<RunnableTool>()
            .ToList();

        if (loadedTools.Count > 0)
            this.ToolsInContext = [..this.ToolsInContext, ..loadedTools];

        return loadedTools;
    }
}