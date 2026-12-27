namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What the user may change about a tool call before it runs, see ToolCallAdjustment.
/// </summary>
public enum ToolCallAdjustmentKind
{
    NONE = 0,

    /// <summary>
    /// The folder the call works in, chosen with the folder selection of the system, e.g., the folder a file search looks in.
    /// </summary>
    FOLDER,
}