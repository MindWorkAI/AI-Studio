using System.Collections.Concurrent;

namespace AIStudio.Provider.Anthropic;

/// <summary>
/// Remembers which strict tools Anthropic could not compile together, until AI Studio is closed.
/// </summary>
/// <remarks>
/// How large the grammar of all strict tools may get is not documented, so only the refusal tells, see
/// AnthropicToolCallingAdapter. Without this memory, every further message with the same tools would be
/// sent twice, attachments included. The names of the tools stand for their schemas: should one of them
/// have changed in the meantime, the tools merely go out without strict mode, where every tool still
/// checks its arguments itself.
/// </remarks>
public sealed class AnthropicStrictToolRefusals
{
    private readonly ConcurrentDictionary<string, bool> refusedSelections = new(StringComparer.Ordinal);

    /// <summary>
    /// Notes that the model refused the strict ones among these tools.
    /// </summary>
    /// <param name="modelId">The ID of the model.</param>
    /// <param name="tools">The tools of the refused request.</param>
    public void Add(string modelId, IEnumerable<AnthropicTool> tools) => this.refusedSelections[ToKey(modelId, tools)] = true;

    /// <summary>
    /// Whether the model refused exactly the strict ones among these tools before.
    /// </summary>
    /// <param name="modelId">The ID of the model.</param>
    /// <param name="tools">The tools of the next request.</param>
    public bool Contains(string modelId, IEnumerable<AnthropicTool> tools) => this.refusedSelections.ContainsKey(ToKey(modelId, tools));

    private static string ToKey(string modelId, IEnumerable<AnthropicTool> tools) => string.Join('\n', tools.Where(tool => tool.Strict).Select(tool => tool.Name).Prepend(modelId));
}