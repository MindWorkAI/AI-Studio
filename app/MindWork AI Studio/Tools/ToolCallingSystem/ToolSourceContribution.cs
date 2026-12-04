namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What a tool source supplies to the registry at one moment.
/// </summary>
/// <remarks>
/// A definition is served only by an implementation of the same source, a collection gathers only
/// tools of the same source, and tools share a settings owner only with tools of the same source.
/// One source can therefore neither give a tool of another source a definition of its own, nor pull
/// such a tool into a collection, which would switch the tool off together with its own tools, nor
/// read the settings of such a tool, its API key included.
/// </remarks>
/// <param name="Implementations">The implementations, found by their implementation key.</param>
/// <param name="Definitions">The definitions, each naming the implementation which runs it.</param>
/// <param name="Collections">The collections which group some of these tools.</param>
public sealed record ToolSourceContribution(
    IReadOnlyList<IToolImplementation> Implementations,
    IReadOnlyList<ToolDefinition> Definitions,
    IReadOnlyList<IToolCollection> Collections)
{
    /// <summary>
    /// A contribution without any tool, e.g., of a source whose plugins are all switched off.
    /// </summary>
    public static readonly ToolSourceContribution NONE = new([], [], []);
}