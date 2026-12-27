using AIStudio.Models;

namespace AIStudio.Provider.Anthropic;

/// <summary>
/// Keeps the strict tools of one request within what the model allows.
/// </summary>
/// <remarks>
/// Anthropic counts over all strict tools of a request together and refuses the whole request when
/// they are too many or have too many optional parameters. So one tool cannot know whether it may be
/// strict: that takes the list of all tools which go out together.<br/><br/>
/// A tool beyond the limits goes out without strict mode instead of staying away. The model then reads
/// the same schema without being bound to it, which is how the tools reach most other providers anyway,
/// and why every tool checks its arguments itself.
/// </remarks>
public static class AnthropicStrictToolBudget
{
    /// <summary>
    /// Decides for each tool of a request whether it stays strict.
    /// </summary>
    /// <remarks>
    /// The tools are asked in the order they go out. One which no longer fits is skipped, and a smaller
    /// one behind it may still be strict. What becomes of a tool therefore depends on the tools before
    /// it alone, so the same selection leads to the same request, and prompt caching keeps working.
    /// </remarks>
    /// <param name="tools">The tools of the request.</param>
    /// <param name="limits">What the model allows.</param>
    /// <returns>All tools in the same order, those beyond the limits without strict mode.</returns>
    public static IList<AnthropicTool> Apply(IEnumerable<AnthropicTool> tools, StrictToolLimits limits)
    {
        var used = StrictToolUsage.NONE;
        var offeredTools = new List<AnthropicTool>();
        foreach (var tool in tools)
        {
            if (!tool.Strict)
            {
                offeredTools.Add(tool);
                continue;
            }

            var usedWithTool = used + StrictToolUsage.Of(tool.InputSchema);
            if (usedWithTool.FitsInto(limits))
            {
                used = usedWithTool;
                offeredTools.Add(tool);
            }
            else
                offeredTools.Add(tool with { Strict = false });
        }

        return offeredTools;
    }

    /// <summary>
    /// Takes strict mode away from all tools of a request.
    /// </summary>
    /// <remarks>
    /// What is left when the tools stay within every number Anthropic states, but are still too large together.
    /// </remarks>
    /// <param name="tools">The tools of the request.</param>
    /// <returns>All tools in the same order, none of them in strict mode.</returns>
    public static IList<AnthropicTool> WithoutStrictMode(IEnumerable<AnthropicTool> tools) => [..tools.Select(tool => tool.Strict ? tool with { Strict = false } : tool)];
}