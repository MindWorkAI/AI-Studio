using AIStudio.Provider;

namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// Drives a conversation in which a model may call tools before it answers.
/// </summary>
/// <remarks>
/// Resolved through dependency injection, so the providers need not know how it works. A caller
/// which needs more than "ask, execute, ask again", such as an agent mode, brings rules of its own
/// instead of another loop, see ToolCallingPolicy.
/// </remarks>
public interface IToolCallingLoop
{
    /// <summary>
    /// Runs the conversation until the model answers, the limits are reached, the request fails, or the rules of the caller end it.
    /// </summary>
    /// <param name="adapter">The adapter for the provider API in use.</param>
    /// <param name="context">The chat, tools, and UI state this run belongs to.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The model's final answer, with the sources the tools contributed.</returns>
    public IAsyncEnumerable<ContentStreamChunk> RunAsync(IToolCallingProviderAdapter adapter, ToolCallingLoopContext context, CancellationToken token = default);
}