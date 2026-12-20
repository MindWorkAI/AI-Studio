using System.Text.Json;

namespace AIStudio.Provider.OpenAI;

/// <summary>
/// Reads the reasoning which a streamed Chat Completions answer carries next to its text.
/// </summary>
/// <remarks>
/// No standard names the field. DeepSeek introduced "reasoning_content", which many servers took
/// over; others, Hetzner and OpenRouter among them, send "reasoning" instead. Both are read here:
/// "reasoning_content" first, since that is the field AI Studio sends back, and "reasoning" where
/// the first one is empty. Only a string counts. A server which puts anything else into
/// "reasoning" must not break reading the line, which is why that field arrives as raw JSON.
/// </remarks>
internal static class ChatCompletionReasoning
{
    /// <summary>
    /// Gives the reasoning of one fragment, whichever of the two fields carried it.
    /// </summary>
    /// <param name="reasoningContent">The field "reasoning_content".</param>
    /// <param name="reasoning">The field "reasoning", as it arrived.</param>
    /// <returns>The reasoning text, or null when the fragment carries none.</returns>
    public static string? GetText(string? reasoningContent, JsonElement? reasoning)
    {
        if (!string.IsNullOrEmpty(reasoningContent))
            return reasoningContent;

        return reasoning is { ValueKind: JsonValueKind.String } text ? text.GetString() : null;
    }
}