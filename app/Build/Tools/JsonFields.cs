using System.Text.Json.Nodes;

namespace Build.Tools;

/// <summary>
/// Reads single fields of JSON objects, such as the answers of the APIs of GitHub and GitLab.
/// </summary>
/// <remarks>
/// Each method answers null when the node is no object, lacks the field, or holds a value of another type, so a
/// changed answer leads to a clear message of the command instead of an exception.
/// </remarks>
public static class JsonFields
{
    /// <summary>
    /// Reads a text field.
    /// </summary>
    /// <param name="node">The JSON object.</param>
    /// <param name="name">The name of the field.</param>
    /// <returns>The text, or null when there is none.</returns>
    public static string? ReadString(JsonNode? node, string name) => node is JsonObject entry && entry[name] is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    /// <summary>
    /// Reads a number field which holds an integer.
    /// </summary>
    /// <param name="node">The JSON object.</param>
    /// <param name="name">The name of the field.</param>
    /// <returns>The number, or null when there is none.</returns>
    public static long? ReadInt64(JsonNode? node, string name) => node is JsonObject entry && entry[name] is JsonValue value && value.TryGetValue(out long number) ? number : null;

    /// <summary>
    /// Reads a field which holds true or false.
    /// </summary>
    /// <param name="node">The JSON object.</param>
    /// <param name="name">The name of the field.</param>
    /// <returns>The value, or null when there is none.</returns>
    public static bool? ReadBoolean(JsonNode? node, string name) => node is JsonObject entry && entry[name] is JsonValue value && value.TryGetValue(out bool flag) ? flag : null;
}