using System.Text.Json;

namespace AIStudio.Provider.OpenAI;

/// <summary>
/// Reads the reasoning which OpenAI-compatible servers stream next to the content of an answer.
/// </summary>
/// <remarks>
/// The servers do not agree on its name: vLLM and DeepSeek send reasoning_content, Ollama, OpenRouter,
/// and Groq send reasoning, and Mistral sends thinking parts within the content. Only a text counts;
/// anything else, such as an object of details, stays unread rather than unreadable.
/// </remarks>
public static class ChatCompletionReasoning
{
    /// <summary>
    /// The text of the reasoning of one line, whichever of the names it arrived under.
    /// </summary>
    /// <param name="reasoningContent">The value under reasoning_content, if any.</param>
    /// <param name="reasoning">The value under reasoning, if any.</param>
    /// <param name="content">The content, whose thinking parts count as well, if any.</param>
    /// <returns>The text, or an empty string when the line carries none.</returns>
    public static string GetText(JsonElement? reasoningContent, JsonElement? reasoning, JsonElement? content = null)
    {
        if (reasoningContent is { ValueKind: JsonValueKind.String } contentValue && contentValue.GetString() is { Length: > 0 } contentText)
            return contentText;

        if (reasoning is { ValueKind: JsonValueKind.String } other && other.GetString() is { Length: > 0 } otherText)
            return otherText;

        return ChatCompletionContent.GetThinking(content);
    }
}