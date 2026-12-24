using AIStudio.Tools.ToolCallingSystem;

using Lua;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Reads what the Execute function of a tool plugin returned.
/// </summary>
/// <remarks>
/// A plugin returns a string, which the model reads as text; a table with text, json, and sources;
/// or nothing, which the model learns in a short sentence. An empty or blank text counts as nothing,
/// since the model would otherwise read an answer without content. Any other key of the table, and any other
/// kind of value, ends the call with an error which says what is allowed: a guess would pass on
/// something the plugin did not mean. A second return value is ignored.<br/><br/>
/// The model reads json when there is one, see ToolExecutionResult.ToModelContent; text then only
/// shows in the trace of the call. A source names a web page by its title and an address starting
/// with http:// or https://. An address on this computer, such as file://, stays reserved for the
/// sources AI Studio builds itself: a click on one opens the file.<br/><br/>
/// Every text loses the secrets of the call. The confidence and the data security the chat has to
/// keep come from the collection of the tool, never from the plugin, see PluginToolImplementation.
/// </remarks>
internal static class ToolPluginResultReader
{
    private const string TEXT = "text";
    private const string JSON = "json";
    private const string SOURCES = "sources";
    private const string TITLE = "title";
    private const string URL = "url";

    /// <summary>
    /// What the model reads when a call returned nothing.
    /// </summary>
    /// <remarks>
    /// In English, as every text for the model, whatever language the user chose.
    /// </remarks>
    internal const string NO_RESULT = "The tool finished without a result.";

    /// <summary>
    /// Reads the values the Execute function returned.
    /// </summary>
    /// <remarks>
    /// Throws a ToolPluginExecutionException when the result does not follow the contract.
    /// </remarks>
    /// <param name="results">The values the function returned.</param>
    /// <param name="redactor">The redactor of the call.</param>
    /// <returns>The result for the model.</returns>
    public static ToolExecutionResult Read(LuaValue[] results, SecretRedactor redactor)
    {
        var result = results.Length > 0 ? results[0] : LuaValue.Nil;
        switch (result.Type)
        {
            case LuaValueType.Nil:
                return new ToolExecutionResult { TextContent = NO_RESULT };

            case LuaValueType.String:
                return new ToolExecutionResult { TextContent = TextOrNoResult(redactor.Redact(result.Read<string>())) };

            case LuaValueType.Table:
                return ReadTable(result.Read<LuaTable>(), redactor);

            default:
                throw Error($"Execute returned a value of the type {result.Type.ToString().ToLowerInvariant()}. Allowed are a string, a table with the keys {TEXT}, {JSON}, and {SOURCES}, or nothing.", redactor);
        }
    }

    private static ToolExecutionResult ReadTable(LuaTable table, SecretRedactor redactor)
    {
        foreach (var (key, _) in ToolPluginLuaValues.Entries(table))
        {
            if (!ToolPluginLuaValues.TryReadText(key, out var name) || name is not (TEXT or JSON or SOURCES))
                throw Error($"The table Execute returned has the key {ToolPluginLuaValues.Describe(key)}. It may only have the keys {TEXT}, {JSON}, and {SOURCES}, and data belongs under {JSON}.", redactor);
        }

        var textValue = table[TEXT];
        string? text = null;
        if (textValue.Type is not LuaValueType.Nil)
        {
            if (!ToolPluginLuaValues.TryReadText(textValue, out var readText))
                throw Error($"The key {TEXT} of the result has to be a string.", redactor);

            text = redactor.Redact(readText);
        }

        var json = ToolPluginLuaJson.FromLua(table[JSON], JSON, redactor);
        var sources = ReadSources(table[SOURCES], redactor);
        return new ToolExecutionResult
        {
            TextContent = json is null ? TextOrNoResult(text) : text,
            JsonContent = json,
            Sources = sources,
        };
    }

    private static IReadOnlyList<Source> ReadSources(LuaValue value, SecretRedactor redactor)
    {
        if (value.Type is LuaValueType.Nil)
            return [];

        if (!ToolPluginLuaValues.TryReadTable(value, out var table) || !ToolPluginLuaValues.TryReadList(table, out var entries))
            throw Error($"The key {SOURCES} of the result has to be a list of tables with the keys {TITLE} and {URL}.", redactor);

        if (entries.Count > ToolPluginLimits.MAX_SOURCES)
            throw Error($"The result names {entries.Count} sources, but at most {ToolPluginLimits.MAX_SOURCES} are allowed.", redactor);

        var sources = new List<Source>(entries.Count);
        for (var position = 1; position <= entries.Count; position++)
        {
            var entry = entries[position - 1];
            if (!ToolPluginLuaValues.TryReadTable(entry, out var source)
                || ToolPluginLuaValues.Entries(source).Any(pair => !ToolPluginLuaValues.TryReadText(pair.Key, out var key) || key is not (TITLE or URL))
                || !ToolPluginLuaValues.TryReadText(source[TITLE], out var title)
                || !ToolPluginLuaValues.TryReadText(source[URL], out var url))
                throw Error($"Source {position} of the result has to be a table with the strings {TITLE} and {URL}, and nothing else.", redactor);

            url = redactor.Redact(url.Trim());
            if (!Uri.TryCreate(url, UriKind.Absolute, out var address) || (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps))
                throw Error($"Source {position} of the result has the address '{url}'. A tool plugin may only name web addresses starting with http:// or https://.", redactor);

            title = redactor.Redact(title.Trim());
            sources.Add(new Source(string.IsNullOrWhiteSpace(title) ? address.AbsoluteUri : title, address.AbsoluteUri, SourceOrigin.TOOL));
        }

        return sources;
    }

    private static string TextOrNoResult(string? text) => string.IsNullOrWhiteSpace(text) ? NO_RESULT : text;

    private static ToolPluginExecutionException Error(string problem, SecretRedactor redactor) => ToolPluginExecutionException.Of($"The tool plugin returned a result AI Studio cannot pass on: {problem}", redactor);
}