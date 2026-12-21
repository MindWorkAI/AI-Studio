namespace AIStudio.Provider;

/// <summary>
/// One event of a server-sent event stream, as it came off the wire.
/// </summary>
/// <remarks>
/// The raw line travels next to its payload because not every decision can be made from the
/// payload alone: the Responses API, for one, ends its stream with an "event:" line which carries
/// no payload at all.
/// </remarks>
/// <param name="Line">The line as it arrived, including its "data:" prefix when it had one.</param>
/// <param name="Data">The payload of a data line, empty for every other kind of line.</param>
public readonly record struct ServerSentEvent(string Line, string Data)
{
    /// <summary>
    /// The last event of a stream which broke off with an error.
    /// </summary>
    /// <remarks>
    /// The reader tells the user about that error itself. Whoever reads the events learns from this
    /// one not to report the same end a second time. It carries no payload, so a reader which looks
    /// at payloads only passes over it.
    /// </remarks>
    public static readonly ServerSentEvent STREAM_FAILURE = new(string.Empty, string.Empty) { IsStreamFailure = true };

    /// <summary>
    /// Whether this event marks a stream which broke off with an error that was reported already.
    /// </summary>
    public bool IsStreamFailure { get; init; }
}