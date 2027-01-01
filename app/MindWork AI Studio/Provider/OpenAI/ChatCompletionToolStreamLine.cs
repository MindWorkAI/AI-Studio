using System.Text.Json;

namespace AIStudio.Provider.OpenAI;

/// <summary>
/// One line of a streamed Chat Completions answer, as the tool calling rounds read it.
/// </summary>
/// <remarks>
/// The plain text path reads the very same lines through its own provider-specific type, which
/// knows about text and about the sources some providers put in it. Reading a line twice costs
/// nothing next to the request it arrived on, and it keeps the tool calls out of a type every
/// provider implements -- including those which never call a tool.
/// </remarks>
/// <param name="Id">The ID of the answer.</param>
/// <param name="Choices">The choices this line adds to.</param>
public sealed record ChatCompletionToolStreamLine(string? Id, IList<ChatCompletionToolStreamChoice?>? Choices)
{
    /// <summary>
    /// What the provider says the request cost, on the one line which carries it.
    /// </summary>
    /// <remarks>
    /// The same block the plain text path reads, and asked for the same way: every streamed
    /// ChatCompletionAPIRequest asks for it, the requests of the tool rounds included. Not a
    /// positional parameter, because nobody but the serializer ever builds this line.
    /// </remarks>
    public ChatCompletionUsage? Usage { get; set; }

    /// <summary>
    /// The times of the request at vLLM, whose operator has to switch them on.
    /// </summary>
    public JsonElement? Metrics { get; set; }

    /// <summary>
    /// The times of the request at llama.cpp, and at Ollama, which runs it.
    /// </summary>
    public JsonElement? Timings { get; set; }

    /// <summary>
    /// States what the server said about the time before the first token.
    /// </summary>
    /// <remarks>
    /// The time to the first token counts from the turn of the request at vLLM, so the queue is no part of it. Read in
    /// the sources of vLLM on 2027-01-01; nobody has seen such an answer yet.
    /// </remarks>
    /// <returns>The times, or ServerTimings.UNKNOWN when the line states none.</returns>
    public ServerTimings GetServerTimings() => new(
        this.Metrics.Find("queue_time_ms").ReadMilliseconds(),
        this.Metrics.Find("time_to_first_token_ms").ReadMilliseconds() ?? this.Timings.Find("prompt_ms").ReadMilliseconds());
}