namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What a tool call is about to do, in sentences the user understands without knowing the tool.
/// </summary>
/// <remarks>
/// The confirmation of a call shows it, see ToolApprovalRequest. A tool of the app describes its own calls, see
/// IToolImplementation.DescribeCallAsync; for a tool which does not, and for a call whose arguments the tool cannot
/// read, ToolExecutor.DescribeCallAsync lists the arguments as the model sent them instead, in Details.
/// </remarks>
/// <param name="Sentences">The sentences, in the order they are read.</param>
public sealed record ToolCallDescription(IReadOnlyList<ToolCallSentence> Sentences)
{
    /// <summary>
    /// The arguments of the call by name, with the sensitive ones masked, or none.
    /// </summary>
    /// <remarks>
    /// Only for a description which cannot say in sentences what the call does. The description of a tool of the
    /// app leaves this empty: its sentences already name every argument which counts. The sentences of a tool
    /// plugin may forget an argument, which AI Studio then lists here, see ToolPluginCallDescriber.
    /// </remarks>
    public IReadOnlyDictionary<string, string> Details { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);
}