namespace AIStudio.Provider;

/// <summary>
/// What a server said about the time it spent on one request before the model wrote its first token.
/// </summary>
/// <remarks>
/// Seen from the app, both times and the way through the network are one wait. Only the server can tell them apart, and only
/// a few do, such as vLLM and llama.cpp. Null means that the server said nothing. A 0 is a time: an idle server lets nobody wait.
/// </remarks>
/// <param name="Queue">How long the request waited for its turn.</param>
/// <param name="Prefill">How long the server read the request, from its turn until the first token.</param>
public readonly record struct ServerTimings(TimeSpan? Queue, TimeSpan? Prefill)
{
    /// <summary>
    /// The times of a request whose server said nothing about them.
    /// </summary>
    public static readonly ServerTimings UNKNOWN = new();

    /// <summary>
    /// Whether the server said anything at all.
    /// </summary>
    public bool IsKnown => this.Queue is not null || this.Prefill is not null;
}