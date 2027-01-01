namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// Keeps large tool results somewhere else, so that they do not fill the context window of the model.
/// </summary>
/// <remarks>
/// The model then reads only the beginning of such a result, how large it is, and how to read the rest. Whoever offloads a
/// result offers the model a tool for that, and leaves the results of this tool whole: otherwise, reading would never end.
/// </remarks>
public interface IToolResultOffloader
{
    /// <summary>
    /// Stores a result when it is too large for the model.
    /// </summary>
    /// <remarks>
    /// Asked after every successful call, with the result as the prompt injection filter left it. An exception leaves the
    /// result whole; only a stop ends the run.
    /// </remarks>
    /// <param name="result">The result.</param>
    /// <param name="token">The cancellation token of the request.</param>
    /// <returns>Where the result is now, or null to leave it whole.</returns>
    public Task<OffloadedToolResult?> OffloadAsync(OffloadableToolResult result, CancellationToken token);
}