namespace AIStudio.Tools.ToolCallingSystem.ToolSearch;

/// <summary>
/// Writes the list of the available tools which the model reads in the description of Search Tools.
/// </summary>
/// <remarks>
/// A model which sees the names knows what it can ask for, and usually needs no search by words at all. The list names
/// every tool a search reaches, whether it is loaded or not, so it stays the same while tools are loaded, and the
/// prompt cache of a provider keeps working.
/// </remarks>
internal static class ToolSearchDescription
{
    /// <summary>
    /// How long the whole description may get.
    /// </summary>
    /// <remarks>
    /// A precaution: some servers may refuse a longer description, although none which AI Studio reaches documents that.
    /// </remarks>
    internal const int MAX_CHARACTERS = 1_024;

    /// <summary>
    /// Appends the names of the tools, grouped by their collection.
    /// </summary>
    /// <remarks>
    /// When the names do not fit, the largest collections say only how many tools they have, and when even that is too
    /// much, the last collections are left out. A search still finds all of them.
    /// </remarks>
    /// <param name="introduction">What the tool does. The names follow it.</param>
    /// <param name="tools">The tools a search reaches, in the order of the list.</param>
    /// <returns>The description, never longer than MAX_CHARACTERS unless the introduction is.</returns>
    public static string Build(string introduction, IReadOnlyList<ToolSearchEntry> tools)
    {
        var collections = tools
            .GroupBy(tool => tool.CollectionId, StringComparer.Ordinal)
            .Select(group => new ListedCollection(group.Key, group.Select(tool => tool.FunctionName).ToList()))
            .ToList();

        while (Write(introduction, collections, isComplete: true).Length > MAX_CHARACTERS && collections.Where(collection => collection.CanBeShortened).MaxBy(collection => collection.Text.Length) is { } largest)
            collections[collections.IndexOf(largest)] = largest with { ShowsNames = false };

        var isComplete = true;
        while (Write(introduction, collections, isComplete).Length > MAX_CHARACTERS && collections.Count > 0)
        {
            isComplete = false;
            collections.RemoveAt(collections.Count - 1);
        }

        return Write(introduction, collections, isComplete);
    }

    private static string Write(string introduction, IReadOnlyList<ListedCollection> collections, bool isComplete) => $"{introduction} {string.Join("; ", collections.Select(collection => collection.Text))}{(isComplete ? "." : "; and more, which a search finds.")}";

    /// <summary>
    /// One collection in the list. A tool which belongs to none forms its own.
    /// </summary>
    private sealed record ListedCollection(string CollectionId, IReadOnlyList<string> FunctionNames)
    {
        public bool ShowsNames { get; init; } = true;

        public bool CanBeShortened => this.ShowsNames && this.FunctionNames.Count > 1;

        public string Text
        {
            get
            {
                if (this.FunctionNames.Count is 1)
                    return this.FunctionNames[0];

                return this.ShowsNames
                    ? $"{this.CollectionId} ({string.Join(", ", this.FunctionNames)})"
                    : $"{this.CollectionId} ({this.FunctionNames.Count} tools)";
            }
        }
    }
}