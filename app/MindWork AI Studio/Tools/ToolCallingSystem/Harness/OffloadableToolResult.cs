using AIStudio.Chat;
using AIStudio.Tools.RAG;

namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// A tool result which may move out of the context of the model, see IToolResultOffloader.
/// </summary>
/// <param name="ToolCallId">The ID of the call.</param>
/// <param name="ToolId">The ID of the tool.</param>
/// <param name="Content">What the model would read.</param>
/// <param name="Passages">The passages of the sources in the result. An offloaded result leaves them out of the answer, which lists only what the model received; whoever reads the rest later hands them on then.</param>
public sealed record OffloadableToolResult(string ToolCallId, string ToolId, string Content, IReadOnlyList<SourcePassage> Passages)
{
    /// <summary>
    /// What the result alone demands of everybody who reads it.
    /// </summary>
    /// <remarks>
    /// The thread of the run takes this over only after the result was offered. Whoever stores the result has to keep the
    /// stricter of both, see ChatThread.CaptureRestrictions.
    /// </remarks>
    public required ChatRestrictions Restrictions { get; init; }

    /// <summary>
    /// The sources of the result, for whoever reads it in another chat.
    /// </summary>
    public IReadOnlyList<Source> Sources { get; init; } = [];

    /// <summary>
    /// The web addresses which the tool returned, as request keys, see ToolCallOutcome.ReturnedWebAddresses.
    /// </summary>
    public IReadOnlyCollection<string> ReturnedWebAddresses { get; init; } = [];
}