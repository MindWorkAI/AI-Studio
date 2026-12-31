namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What a tool call is about to do, in sentences the user understands without knowing the tool.
/// </summary>
/// <remarks>
/// The confirmation of a call shows it, see ToolApprovalRequest. A tool of the app describes its own calls, see
/// IToolImplementation.DescribeCallAsync; for a tool which does not, or which fails to, ToolExecutor.ProposeCallAsync
/// lists the arguments as the model sent them instead, in Details.
/// </remarks>
/// <param name="Sentences">The sentences, in the order they are read.</param>
public sealed record ToolCallDescription(IReadOnlyList<ToolCallSentence> Sentences)
{
    /// <summary>
    /// The arguments of the call by name, with the sensitive ones masked, or none.
    /// </summary>
    /// <remarks>
    /// Only for a description which cannot say in sentences what the call does. A description of a tool leaves
    /// this empty: its sentences already name every argument which counts.
    /// </remarks>
    public IReadOnlyDictionary<string, string> Details { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// What the call would work on, for a tool which has to keep to it once the user confirmed the call, or null.
    /// </summary>
    public IToolCallScope? Scope { get; init; }
}