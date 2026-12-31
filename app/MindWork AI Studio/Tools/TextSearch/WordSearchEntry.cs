namespace AIStudio.Tools.TextSearch;

/// <summary>
/// What the word search knows about one thing it can find, such as a tool.
/// </summary>
public sealed record WordSearchEntry
{
    /// <summary>
    /// The ID which a search returns.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// The name by which a query calls this entry and no other, such as "read_file". It stands in the texts as well
    /// when its words are to be found.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// The texts whose words are searched.
    /// </summary>
    public required IReadOnlyList<WeightedTexts> Texts { get; init; }
}