using AIStudio.Tools.RAG;

namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// A tool result which may move out of the context of the model, see IToolResultOffloader.
/// </summary>
/// <param name="ToolCallId">The ID of the call.</param>
/// <param name="ToolId">The ID of the tool.</param>
/// <param name="Content">What the model would read.</param>
/// <param name="Passages">The passages of the sources in the result. An offloaded result leaves them out of the answer, which lists only what the model received; whoever reads the rest later hands them on then.</param>
public sealed record OffloadableToolResult(string ToolCallId, string ToolId, string Content, IReadOnlyList<SourcePassage> Passages);