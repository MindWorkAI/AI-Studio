using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Hashes what the model reads about the tools and collections of a plugin, so that a later version can be compared with it.
/// </summary>
/// <remarks>
/// The texts are hashed as the plugin wrote them, before the prompt injection filter: a new version of
/// the filter must not look like a change of the plugin. They are joined as a JSON list, so that no
/// text can run into the next one.
/// </remarks>
internal static class ToolPluginTextHashes
{
    /// <summary>
    /// Hashes what the model reads about a tool: its description and the schema of its arguments.
    /// </summary>
    public static string Of(ToolPluginTool tool) => HashOf(tool.DescriptionForLLM, tool.Parameters.Schema.GetRawText());

    /// <summary>
    /// Hashes what the model reads about a collection: its description and its instructions.
    /// </summary>
    public static string Of(ToolPluginCollection collection) => HashOf(collection.DescriptionForLLM, collection.SystemPrompt);

    private static string HashOf(params string[] texts)
    {
        var list = new JsonArray(texts.Select(JsonNode? (text) => JsonValue.Create(text)).ToArray());
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(list.ToJsonString())));
    }
}