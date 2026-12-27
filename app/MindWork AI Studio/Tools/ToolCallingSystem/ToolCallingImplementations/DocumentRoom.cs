namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;

/// <summary>
/// The room for a whole document in the chat of a call, or why no document is attached there, see
/// WebDocumentAttacher.MeasureRoomAsync.
/// </summary>
public sealed record DocumentRoom
{
    private DocumentRoom()
    {
    }

    /// <summary>
    /// The tokens a document may take, or null when no document is attached, see NotAttachedBecause.
    /// </summary>
    public int? Tokens { get; private init; }

    /// <summary>
    /// Why no document is attached, or null when there is room.
    /// </summary>
    public DocumentNotAttachedReason? NotAttachedBecause { get; private init; }

    /// <summary>
    /// States the room for a document.
    /// </summary>
    /// <param name="tokens">The tokens a document may take. Greater than zero.</param>
    /// <returns>The room.</returns>
    public static DocumentRoom Of(int tokens)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tokens);
        return new() { Tokens = tokens };
    }

    /// <summary>
    /// States that no document is attached.
    /// </summary>
    /// <param name="reason">Why no document is attached.</param>
    /// <returns>The room.</returns>
    public static DocumentRoom None(DocumentNotAttachedReason reason) => new() { NotAttachedBecause = reason };
}