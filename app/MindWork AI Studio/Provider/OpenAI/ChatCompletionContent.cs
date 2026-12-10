using System.Text;
using System.Text.Json;

namespace AIStudio.Provider.OpenAI;

internal static class ChatCompletionContent
{
    public static string? GetText(JsonElement? content)
    {
        if (content is not { } value)
            return null;

        if (value.ValueKind is JsonValueKind.String)
            return value.GetString();

        if (value.ValueKind is not JsonValueKind.Array)
            return null;

        var text = new StringBuilder();
        foreach (var chunk in value.EnumerateArray())
        {
            if (chunk.ValueKind is JsonValueKind.String)
            {
                text.Append(chunk.GetString());
                continue;
            }

            if (chunk.ValueKind is not JsonValueKind.Object ||
                !chunk.TryGetProperty("type", out var type) ||
                type.ValueKind is not JsonValueKind.String ||
                !string.Equals(type.GetString(), "text", StringComparison.Ordinal) ||
                !chunk.TryGetProperty("text", out var textElement) ||
                textElement.ValueKind is not JsonValueKind.String)
                continue;

            text.Append(textElement.GetString());
        }

        return text.Length == 0 ? null : text.ToString();
    }

    /// <summary>
    /// Tells whether the content carries thinking as a part of its own.
    /// </summary>
    /// <remarks>
    /// Mistral's API sends the thinking of its reasoning models this way, as a part of the type
    /// "thinking" next to the parts of the type "text". GetText leaves such a part out, so the
    /// thinking never shows; this only tells that the model is thinking, cf. ContentStreamChunk.IsReasoning.
    /// </remarks>
    /// <param name="content">The content as it arrived.</param>
    /// <returns>True when one of the parts of the content is thinking.</returns>
    public static bool HasThinking(JsonElement? content)
    {
        if (content is not { ValueKind: JsonValueKind.Array } parts)
            return false;

        foreach (var part in parts.EnumerateArray())
            if (part.ValueKind is JsonValueKind.Object &&
                part.TryGetProperty("type", out var type) &&
                type.ValueKind is JsonValueKind.String &&
                string.Equals(type.GetString(), "thinking", StringComparison.Ordinal))
                return true;

        return false;
    }
}
