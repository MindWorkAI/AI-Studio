namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Where a component shows its tool selection.
/// </summary>
public enum ToolSelectionPlacement
{
    /// <summary>
    /// The component has no tool selection.
    /// </summary>
    NONE,

    /// <summary>
    /// The component always shows its tool selection, as the chat does.
    /// </summary>
    ALWAYS_VISIBLE,

    /// <summary>
    /// The component shows its tool selection as long as the user or the organization does not hide it.
    /// </summary>
    OPTIONAL,

    /// <summary>
    /// The component chooses its tools in a field of its own, next to its instructions, as the batch processing
    /// does, so the tool selection below the form never shows.
    /// </summary>
    OWN_FIELD,
}