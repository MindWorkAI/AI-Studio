using System.Runtime.CompilerServices;

using AIStudio.Provider;
using AIStudio.Tools.ToolCallingSystem.Harness;

namespace AIStudio.Tests.Provider.ToolCalling;

/// <summary>
/// Plays back the stream of a provider for the adapter tests, the way the shared stream reader hands it out.
/// </summary>
internal static class ScriptedStream
{
    /// <summary>
    /// Ends a stream the way a timeout or a broken connection does: the lines before it go out, and the reader, which has told
    /// the user about the error, closes the stream with <see cref="ServerSentEvent.STREAM_FAILURE"/>.
    /// </summary>
    public const string BROKEN_OFF = "<broken off>";

    /// <summary>
    /// Hands out the given payloads as data lines.
    /// </summary>
    /// <param name="data">The payloads, one per line; <see cref="BROKEN_OFF"/> breaks the stream off right there.</param>
    /// <param name="token">The cancellation token.</param>
    public static async IAsyncEnumerable<ServerSentEvent> Lines(string[] data, [EnumeratorCancellation] CancellationToken token = default)
    {
        foreach (var line in data)
        {
            token.ThrowIfCancellationRequested();
            if (line is BROKEN_OFF)
            {
                yield return ServerSentEvent.STREAM_FAILURE;
                yield break;
            }

            yield return new ServerSentEvent($"data: {line}", line);
        }

        await Task.CompletedTask;
    }

    /// <summary>
    /// Runs the next round of the given adapter and tells whether it ended with an outcome.
    /// </summary>
    public static async Task<bool> RoundCompletesAsync(IToolCallingProviderAdapter adapter)
    {
        var completes = false;
        await foreach (var streamEvent in adapter.ExecuteRoundAsync(null, true))
            completes |= streamEvent.Kind is ToolCallingStreamEventKind.ROUND_COMPLETED;

        return completes;
    }
}