using System.Text;

using AIStudio.Chat;

namespace AIStudio.Tools.ToolCallingSystem.ToolSearch;

/// <summary>
/// The tools a call is about to load, and what the model reads about them.
/// </summary>
/// <remarks>
/// Shared by a search and by the call of a tool the model did not load before, so both bring the same tools along and
/// say the same about them. It only prepares: the loop loads the tools, see ToolLoadingCalls.
/// </remarks>
internal sealed class ToolLoad
{
    private readonly ToolOffer offer;

    private ToolLoad(ToolOffer offer, IReadOnlyList<RunnableTool> newTools, IReadOnlyList<RunnableTool> knownTools, IReadOnlyList<BlockedTool> blockedTools)
    {
        this.offer = offer;
        this.NewTools = newTools;
        this.KnownTools = knownTools;
        this.BlockedTools = blockedTools;
    }

    /// <summary>
    /// The tools the model does not know yet, together with those they bring along.
    /// </summary>
    public IReadOnlyList<RunnableTool> NewTools { get; }

    /// <summary>
    /// The tools which were asked for although the model knows them already.
    /// </summary>
    public IReadOnlyList<RunnableTool> KnownTools { get; }

    /// <summary>
    /// The tools which were asked for but may not run now.
    /// </summary>
    public IReadOnlyList<BlockedTool> BlockedTools { get; }

    /// <summary>
    /// Finds out which tools to load.
    /// </summary>
    /// <remarks>
    /// The request offers only what was allowed when it began. Meanwhile, the chat may have received content which keeps
    /// a tool back, e.g., from a mailbox. Loading such a tool would only have the model call it in vain.
    /// </remarks>
    /// <param name="offer">The tools of the answer.</param>
    /// <param name="chatThread">The chat, which may keep back some tools by now.</param>
    /// <param name="toolIds">The tools which were asked for.</param>
    /// <returns>What to load, and what to say about the others.</returns>
    public static ToolLoad Prepare(ToolOffer offer, ChatThread chatThread, IReadOnlyList<string> toolIds)
    {
        var newTools = new List<RunnableTool>();
        var knownTools = new List<RunnableTool>();
        var blockedTools = new List<BlockedTool>();
        foreach (var tool in toolIds.Select(offer.Get).OfType<RunnableTool>())
        {
            if (ToolExecutor.GetBlockReason(tool.Implementation, chatThread) is { } reason)
            {
                blockedTools.Add(new(tool, reason));
                continue;
            }

            if (offer.IsInContext(tool.Definition.Id))
                knownTools.Add(tool);
            else
                newTools.Add(tool);

            // Also for a tool the model knows: what comes along with it may have been kept back when it was loaded.
            newTools.AddRange(ToolSelectionRules.GetToolsLoadedAlong(tool.Definition.Id)
                .Select(offer.Get)
                .OfType<RunnableTool>()
                .Where(companion => !offer.IsInContext(companion.Definition.Id) && ToolExecutor.GetBlockReason(companion.Implementation, chatThread) is null));
        }

        return new(offer, newTools.DistinctBy(tool => tool.Definition.Id, StringComparer.Ordinal).ToList(), knownTools, blockedTools);
    }

    /// <summary>
    /// Appends the usage instructions of the new tools, which the system prompt of this answer does not hold.
    /// </summary>
    /// <remarks>
    /// The instructions of a collection are left out when the model knows one of its tools, since they came along with that one.
    /// </remarks>
    /// <param name="text">The text to continue.</param>
    public void AppendInstructions(StringBuilder text)
    {
        var knownCollectionIds = this.offer.ToolsInContext
            .Select(tool => tool.Definition.CollectionPrompt?.CollectionId)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);

        foreach (var section in ToolSelectionRules.BuildPolicySections(this.NewTools.Select(tool => tool.Definition), knownCollectionIds))
        {
            text.AppendLineLF();
            text.AppendLineLF(section);
        }
    }

    /// <summary>
    /// Lists tools by the names the model calls them.
    /// </summary>
    public static string ListNames(IEnumerable<RunnableTool> tools) => string.Join(", ", tools.Select(tool => $"`{tool.Definition.Function.Name}`"));

    /// <summary>
    /// A tool which may not run now, and why.
    /// </summary>
    public sealed record BlockedTool(RunnableTool Tool, string Reason);
}