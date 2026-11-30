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
    /// The thoughts among the parts of the content, for a provider which sends them as parts of their
    /// own, as Mistral does: {"type":"thinking","thinking":[{"type":"text","text":"..."}]}.
    /// </summary>
    /// <param name="content">The content as it arrived.</param>
    /// <returns>The thoughts, or an empty string when the content holds none.</returns>
    public static string GetThinking(JsonElement? content)
    {
        if (content is not { ValueKind: JsonValueKind.Array } value)
            return string.Empty;

        var thinking = new StringBuilder();
        foreach (var chunk in value.EnumerateArray())
        {
            if (chunk.ValueKind is JsonValueKind.Object &&
                chunk.TryGetProperty("type", out var type) &&
                type.ValueKind is JsonValueKind.String &&
                string.Equals(type.GetString(), "thinking", StringComparison.Ordinal) &&
                chunk.TryGetProperty("thinking", out var thoughts))
                thinking.Append(GetText(thoughts));
        }

        return thinking.ToString();
    }
}
