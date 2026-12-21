namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Builds the names of tools and collections which come from outside the app, such as from a plugin.
/// </summary>
/// <remarks>
/// Such a name is the prefix of its source, two underscores, and the name the source gave, e.g.
/// acme_hr__find_employee. It serves as the ID of the tool, its implementation key, and the name of
/// its function at once, so it meets the rules of a function name, see ToolExecutor.IsValidFunctionName.
/// The prefix keeps one source from taking over a tool of another one.<br/><br/>
/// The name a source gave starts with no underscore and holds no two underscores in a row. Only then
/// does every combined name split into its prefix and its name in exactly one way: otherwise, the
/// prefix ab with the name c__d and the prefix ab__c with the name d would both become ab__c__d.
/// </remarks>
public static class PrefixedToolNames
{
    /// <summary>
    /// What stands between the prefix and the name.
    /// </summary>
    public const string SEPARATOR = "__";

    /// <summary>
    /// The combined name of a tool or a collection.
    /// </summary>
    /// <param name="prefix">The prefix of the source, e.g., the namespace of a plugin.</param>
    /// <param name="name">The name the source gave.</param>
    public static string Combine(string prefix, string name) => $"{prefix}{SEPARATOR}{name}";

    /// <summary>
    /// How many characters a name may have with the given prefix.
    /// </summary>
    /// <param name="prefix">The prefix of the source.</param>
    public static int MaxNameLength(string prefix) => ToolExecutor.MAX_FUNCTION_NAME_LENGTH - prefix.Length - SEPARATOR.Length;

    /// <summary>
    /// Whether a name the source gave leads to a valid combined name, which splits in one way only.
    /// </summary>
    /// <param name="prefix">The prefix of the source.</param>
    /// <param name="name">The name the source gave.</param>
    public static bool IsValid(string prefix, string name) =>
        name.Length > 0 &&
        !name.StartsWith('_') &&
        !name.Contains(SEPARATOR, StringComparison.Ordinal) &&
        ToolExecutor.IsValidFunctionName(Combine(prefix, name));
}