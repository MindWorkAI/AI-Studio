namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// The room a running answer has left in the context window of its model, or why nobody knows it, see
/// ContextWindowRoom.MeasureAsync.
/// </summary>
public sealed record MeasuredRoom
{
    private MeasuredRoom()
    {
    }

    /// <summary>
    /// The tokens left before the share of the window from which AI Studio asks before it sends, zero when nothing is
    /// left, or null when nobody knows, see UnmeasuredBecause.
    /// </summary>
    public int? Tokens { get; private init; }

    /// <summary>
    /// Why nobody knows the room, or null when it was measured.
    /// </summary>
    public UnmeasuredRoomReason? UnmeasuredBecause { get; private init; }

    /// <summary>
    /// States a room which was measured.
    /// </summary>
    /// <param name="tokens">The tokens left. Zero or more.</param>
    /// <returns>The room.</returns>
    public static MeasuredRoom Of(int tokens)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tokens);
        return new() { Tokens = tokens };
    }

    /// <summary>
    /// States a room which nobody knows.
    /// </summary>
    /// <param name="reason">Why nobody knows it.</param>
    /// <returns>The room.</returns>
    public static MeasuredRoom Unmeasured(UnmeasuredRoomReason reason) => new() { UnmeasuredBecause = reason };
}