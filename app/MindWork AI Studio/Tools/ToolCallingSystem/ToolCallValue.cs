using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// A value which a sentence of a tool call description puts in place of one of its placeholders, such as the query
/// of a search.
/// </summary>
/// <remarks>
/// The confirmation sets every value apart from the words around it, see ToolCallSentence, so that a value which the
/// model wrote cannot pass itself off as a sentence of the app. A value of several items, such as the mailboxes of a
/// search, sets each of its items apart.
/// </remarks>
/// <param name="Items">The items of the value; one for most values, never none.</param>
public sealed record ToolCallValue(IReadOnlyList<string> Items)
{
    /// <summary>
    /// A value of a single text, such as a query or a web address.
    /// </summary>
    /// <param name="text">The text, as it is to be shown.</param>
    public static ToolCallValue Of(string text) => new([text]);

    /// <summary>
    /// A value of a single number, written the way the language in use writes its numbers.
    /// </summary>
    /// <param name="number">The number.</param>
    public static ToolCallValue Of(int number) => new([number.ToString("N0", I18N.I.Culture)]);

    /// <summary>
    /// A value of several items, such as the names of the data sources a search covers.
    /// </summary>
    /// <param name="items">The items, in the order they are to be shown.</param>
    public static ToolCallValue List(IReadOnlyList<string> items) => new(items);
}