using System.Text.Json;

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
    /// The collection the tool belongs to, or its own ID when it belongs to none.
    /// </summary>
    public required string CollectionId { get; init; }

    /// <summary>
    /// What the tool does, in one sentence for the model.
    /// </summary>
    public string Summary { get; init; } = string.Empty;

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

    /// <summary>
    /// Collects what a tool and its collection say about themselves.
    /// </summary>
    /// <param name="tool">The tool, as the request offers it.</param>
    /// <param name="collection">The declared collection of the tool, or null when it belongs to none.</param>
    /// <returns>The entry.</returns>
    internal static ToolSearchEntry Of(RunnableTool tool, RegisteredCollection? collection)
    {
        var function = tool.Definition.Function;
        return new()
        {
            ToolId = tool.Definition.Id,
            FunctionName = function.Name,
            CollectionId = collection?.Definition.Id ?? tool.Definition.Id,
            Summary = GetFirstSentence(function.DescriptionForLLM),
            DisplayNames = [tool.Implementation.GetDisplayName()],
            Descriptions = [function.DescriptionForLLM, tool.Implementation.GetDescription(), ..GetParameterNames(function.Parameters)],
            CollectionTexts = collection is null ? [] : [collection.Collection.GetDisplayName(), collection.Collection.GetDescription(), collection.Definition.DescriptionForLLM],
        };
    }

    private static IEnumerable<string> GetParameterNames(JsonElement parameters) => parameters.ValueKind is JsonValueKind.Object && parameters.TryGetProperty("properties", out var properties) && properties.ValueKind is JsonValueKind.Object
        ? properties.EnumerateObject().Select(parameter => parameter.Name)
        : [];

    /// <summary>
    /// The first sentence of a text. A point within an abbreviation, such as "e.g., this", ends none.
    /// </summary>
    private static string GetFirstSentence(string text)
    {
        for (var index = text.IndexOf(". ", StringComparison.Ordinal); index >= 0; index = text.IndexOf(". ", index + 1, StringComparison.Ordinal))
            if (index + 2 < text.Length && char.IsUpper(text[index + 2]))
                return text[..(index + 1)];

        return text;
    }
}