using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.Extensions.Logging.Abstractions;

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
    /// <param name="settingsManager">The settings of the app; when left out, those of a new installation.</param>
    /// <param name="knownFileContents">What the AI knows of the files in its answer; when left out, nothing.</param>
    /// <param name="calculationResults">The calculation results of the chat; when left out, the chat keeps none.</param>
    /// <param name="offeredToolDefinitions">The tools of the request; when left out, none.</param>
    public static ToolCallDescriptionContext Context(IReadOnlyDictionary<string, string>? settingsValues = null, ChatThread? chatThread = null, ConfidenceLevel confidence = ConfidenceLevel.HIGH, SettingsManager? settingsManager = null, KnownFileContents? knownFileContents = null, CalculationResultStore? calculationResults = null, IReadOnlyList<ToolDefinition>? offeredToolDefinitions = null) => new()
    {
        SettingsManager = settingsManager ?? new SettingsManager(NullLogger<SettingsManager>.Instance, null!),
        ChatThread = chatThread ?? new ChatThread(),
        Provider = new NoProvider(),
        ProviderConfidence = confidence,
        SettingsValues = settingsValues ?? new Dictionary<string, string>(StringComparer.Ordinal),
        TimeZone = TimeZoneInfo.Utc,
        KnownFileContents = knownFileContents ?? new KnownFileContents(),
        CalculationResults = calculationResults,
        OfferedToolDefinitions = offeredToolDefinitions ?? [],
    };

    /// <summary>
    /// Why a tool refuses a call before anybody is asked to confirm it.
    /// </summary>
    /// <param name="tool">The tool.</param>
    /// <param name="argumentsJson">The arguments as JSON.</param>
    /// <param name="context">What the call would run with.</param>
    /// <typeparam name="TException">How the tool refuses the call.</typeparam>
    public static async Task<string> RefusalOf<TException>(IToolImplementation tool, string argumentsJson, ToolCallDescriptionContext context) where TException : Exception
    {
        var refusal = await Assert.ThrowsAsync<TException>(async () => await tool.DescribeCallAsync(Arguments(argumentsJson), context));
        return refusal!.Message;
    }

    /// <summary>
    /// Why a tool refuses a call, after checking that the call is refused in the same words in its run.
    /// </summary>
    /// <param name="tool">The tool.</param>
    /// <param name="argumentsJson">The arguments as JSON.</param>
    /// <param name="context">What the call would run with.</param>
    /// <typeparam name="TException">How the tool refuses the call.</typeparam>
    public static async Task<string> RefusalBeforehandAndInTheRun<TException>(IToolImplementation tool, string argumentsJson, ToolCallDescriptionContext context) where TException : Exception
    {
        var beforehand = await RefusalOf<TException>(tool, argumentsJson, context);
        var inTheRun = await Assert.ThrowsAsync<TException>(async () => await tool.ExecuteAsync(Arguments(argumentsJson), new ToolExecutionContext
        {
            Definition = tool.GetDefinition(),
            ChatThread = context.ChatThread,
            Provider = context.Provider,
            ProviderConfidence = context.ProviderConfidence,
            SettingsManager = context.SettingsManager,
            SettingsValues = context.SettingsValues,
            OfferedToolDefinitions = context.OfferedToolDefinitions,
            KnownFileContents = context.KnownFileContents,
            CalculationResults = context.CalculationResults,
        }));

        Assert.That(beforehand, Is.EqualTo(inTheRun!.Message), "The model reads the same refusal, whether or not the call had to be confirmed.");
        return beforehand;
    }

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