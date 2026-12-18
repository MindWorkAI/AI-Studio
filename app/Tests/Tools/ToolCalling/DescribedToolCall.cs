using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// What the tests of the descriptions of tool calls share: arguments, a context, and the text a confirmation shows.
/// </summary>
internal static class DescribedToolCall
{
    /// <summary>
    /// The arguments a model passed.
    /// </summary>
    /// <param name="json">The arguments as JSON.</param>
    public static JsonElement Arguments(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    /// <summary>
    /// What a call would run with.
    /// </summary>
    /// <param name="settingsValues">The settings of the tool; when left out, none.</param>
    /// <param name="chatThread">The chat of the call; when left out, a new one.</param>
    /// <param name="confidence">How much the user trusts the provider; when left out, highly.</param>
    public static ToolCallDescriptionContext Context(IReadOnlyDictionary<string, string>? settingsValues = null, ChatThread? chatThread = null, ConfidenceLevel confidence = ConfidenceLevel.HIGH) => new()
    {
        ChatThread = chatThread ?? new ChatThread(),
        Provider = new NoProvider(),
        ProviderConfidence = confidence,
        SettingsValues = settingsValues ?? new Dictionary<string, string>(StringComparer.Ordinal),
        TimeZone = TimeZoneInfo.Utc,
    };

    /// <summary>
    /// The text a confirmation shows for a description, with each value in square brackets.
    /// </summary>
    /// <param name="description">The description.</param>
    public static string Show(ToolCallDescription? description)
    {
        Assert.That(description, Is.Not.Null, "A tool of the app describes its calls itself.");
        Assert.That(description!.Details, Is.Empty, "A tool which describes its calls lists no arguments.");
        return string.Concat(ToolCallSentenceTemplate.Render(description.Sentences).Select(part => part.IsValue ? $"[{part.Text}]" : part.Text));
    }
}