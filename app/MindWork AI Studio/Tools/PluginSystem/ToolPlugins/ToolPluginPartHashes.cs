using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Hashes each connection, collection, and tool of a plugin, so that a later version can be compared with it.
/// </summary>
/// <remarks>
/// Everything a plugin declares about a part counts, not only what the model reads: a collection which
/// lets more providers see its data, or a tool which now changes data, is a change the user has to
/// notice before they consent again.<br/><br/>
/// The texts are hashed as the plugin wrote them, before the prompt injection filter: a new version of
/// the filter must not look like a change of the plugin. All values are joined as a JSON list, so that
/// none can run into the next one.
/// </remarks>
internal static class ToolPluginPartHashes
{
    /// <summary>
    /// Hashes a connection with all of its fields.
    /// </summary>
    public static string Of(ToolPluginConnection connection) => HashOf(connection.Name, new JsonArray(connection.Fields.Select(JsonNode? (field) => new JsonArray(field.Key, field.Title, field.IsSecret, field.IsRequired)).ToArray()));

    /// <summary>
    /// Hashes a collection: its texts, which providers may get its data, and its tools.
    /// </summary>
    public static string Of(ToolPluginCollection collection) => HashOf(collection.Name, collection.Description, collection.DescriptionForLLM, collection.SystemPrompt, collection.MinimumConfidence?.ToString(), collection.DataSecurity?.ToString(), ListOf(collection.ToolKeys));

    /// <summary>
    /// Hashes a tool: its texts, its arguments, and what it may do.
    /// </summary>
    public static string Of(ToolPluginTool tool) => HashOf(tool.CollectionKey, tool.Title, tool.Description, tool.DescriptionForLLM, ListOf(tool.Confirmation.Select(sentence => sentence.Text)), tool.Effect.ToString(), ListOf(tool.Uses), tool.Timeout.Ticks, tool.Parameters.Schema.GetRawText());

    private static JsonArray ListOf(IEnumerable<string> texts) => new(texts.Select(JsonNode? (text) => JsonValue.Create(text)).ToArray());

    private static string HashOf(params JsonNode?[] values) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(new JsonArray(values).ToJsonString())));
}