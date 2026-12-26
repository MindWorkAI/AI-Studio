using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Provider.ToolCalling;

/// <summary>
/// Runs the scripted stream of a provider up to the answer the user sees, with and without tools.
/// </summary>
/// <remarks>
/// A request with tools goes through the adapter of its provider and the loop, one without tools through the reader in
/// BaseProvider. Both have to tell the user the same about an answer which ended early.
/// </remarks>
internal static class ScriptedAnswer
{
    /// <summary>
    /// Runs a conversation with tools.
    /// </summary>
    /// <param name="adapter">The adapter, whose requests are answered by a script.</param>
    public static async Task<ContentText> WithToolsAsync(IToolCallingProviderAdapter adapter)
    {
        // Needs nothing of the application around it, cf. ToolCallingLoopTests:
        var context = new ToolCallingLoopContext
        {
            ChatThread = new(),
            RunnableTools = [],
            ToolExecutor = new(null!, null!, null!, NullLogger<ToolExecutor>.Instance),
            Provider = new NoProvider(),
            CurrentAssistantContent = null,
            ProviderInstanceName = "Test provider",
            ProviderType = LLMProviders.NONE,
            ModelId = "test-model",
        };

        return await ShownAsync(new ToolCallingLoop(NullLogger<ToolCallingLoop>.Instance).RunAsync(adapter, context));
    }

    /// <summary>
    /// Reads the answer of a request without tools, sent to an API which streams data lines alone.
    /// </summary>
    /// <param name="data">The payloads of the stream, one per line.</param>
    /// <typeparam name="TDelta">The type of the lines which carry the answer.</typeparam>
    /// <typeparam name="TAnnotation">The type of the lines which carry sources.</typeparam>
    public static Task<ContentText> WithoutToolsAsync<TDelta, TAnnotation>(params string[] data) where TDelta : IResponseStreamLine where TAnnotation : IAnnotationStreamLine
        => FinishedAsync(BaseProvider.ReadChatCompletionStream<TDelta, TAnnotation>(ScriptedStream.Lines(data, new())));

    /// <summary>
    /// Takes the raw chunks of an answer through what BaseProvider does with them before they leave.
    /// </summary>
    private static Task<ContentText> FinishedAsync(IAsyncEnumerable<ContentStreamChunk> answer)
        => ShownAsync(InlineThinkingSeparator.SeparateAsync(answer).WithEarlyEndLast(NullLogger.Instance, "Test provider", LLMProviders.NONE));

    /// <summary>
    /// Applies the chunks to an answer, the way the chat does it.
    /// </summary>
    private static async Task<ContentText> ShownAsync(IAsyncEnumerable<ContentStreamChunk> chunks)
    {
        var answer = new ContentText { InitialRemoteWait = true };
        await foreach (var chunk in chunks)
            answer.ApplyStreamChunk(chunk, "test-model", 1);

        return answer;
    }
}