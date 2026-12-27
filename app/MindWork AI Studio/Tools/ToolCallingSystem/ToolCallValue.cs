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
/// <param name="BreaksAnywhere">Whether the value may break between any two of its characters, as a path or a web
/// address may, see OfPath.</param>
public sealed record ToolCallValue(IReadOnlyList<string> Items, bool BreaksAnywhere = false)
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
    /// A value of a path to a file or a folder, which may break between any two of its characters.
    /// </summary>
    /// <remarks>
    /// A path has no spaces to break at, so the justified confirmation would move a long one as a whole to the next
    /// line and stretch the line in front of it into wide gaps. Broken anywhere, it starts right behind the words in
    /// front of it and fills each line.
    /// </remarks>
    /// <param name="path">The path, as it is to be shown.</param>
    public static ToolCallValue OfPath(string path) => new([path], true);

    /// <summary>
    /// A value of a web address, which may break between any two of its characters, as a path may, see OfPath.
    /// </summary>
    /// <param name="address">The address, as it is to be shown.</param>
    public static ToolCallValue OfAddress(string address) => new([address], true);

    /// <summary>
    /// A value of several items, such as the names of the data sources a search covers.
    /// </summary>
    /// <param name="items">The items, in the order they are to be shown.</param>
    public static ToolCallValue List(IReadOnlyList<string> items) => new(items);

    /// <summary>
    /// A value of several paths, such as the folders of a search, each of which may break anywhere, see OfPath.
    /// </summary>
    /// <param name="paths">The paths, in the order they are to be shown.</param>
    public static ToolCallValue ListOfPaths(IReadOnlyList<string> paths) => new(paths, true);
}