namespace AIStudio.Provider;

/// <summary>
/// How long one request to a model took, and for what.
/// </summary>
/// <remarks>
/// Measured by AI Studio, so the way over the network is part of it, and the queue of the server as well. What the server
/// says about its own times is ServerTimings. The phases add up to the total, together with the failed attempts of the
/// request, see ModelRequestFailedAttempt.
/// </remarks>
/// <param name="Total">The time from sending the request until its stream ended, all attempts included.</param>
/// <param name="Prefill">The time from the last attempt until the model began to write or was seen thinking. All of it when neither happened.</param>
/// <param name="Thinking">
/// How long the model was seen thinking, or null when it was not. A model whose provider keeps quiet about it thinks
/// during the prefill.
/// </param>
/// <param name="Writing">How long the model wrote text and tool calls, or null when it wrote nothing.</param>
public sealed record ModelRequestTimes(TimeSpan Total, TimeSpan Prefill, TimeSpan? Thinking, TimeSpan? Writing);