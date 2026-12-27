namespace AIStudio.Tools.ToolCallingSystem.ToolSearch;

/// <summary>
/// What the tool search knows about one tool.
/// </summary>
/// <remarks>
/// The texts may be in more than one language: the model reads the English ones, while the user asks in the language
/// of the app, and the model often searches in the words of the user.
/// </remarks>
public sealed record ToolSearchEntry
{
    public required string ToolId { get; init; }

    /// <summary>
    /// The name by which the model calls the tool.
    /// </summary>
    public required string FunctionName { get; init; }

    /// <summary>
    /// The names people know the tool by. A word found here counts most.
    /// </summary>
    public IReadOnlyList<string> DisplayNames { get; init; } = [];

    /// <summary>
    /// What the tool does, and the names of its parameters.
    /// </summary>
    public IReadOnlyList<string> Descriptions { get; init; } = [];

    /// <summary>
    /// The names of the tool's collection and what the collection does. A word found here counts least, since it
    /// speaks for all tools of the collection alike.
    /// </summary>
    public IReadOnlyList<string> CollectionTexts { get; init; } = [];
}