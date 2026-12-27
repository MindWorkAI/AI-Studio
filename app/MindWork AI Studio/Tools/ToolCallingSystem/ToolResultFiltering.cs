namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Who filters the result of a tool for prompt injections before a model reads it.
/// </summary>
/// <remarks>
/// Content fetched from outside AI Studio, such as a web page or a mail, is written by others and
/// may carry instructions meant for the model. See "Content Fetched From Outside AI Studio" in
/// documentation/Tools.md.
/// </remarks>
public enum ToolResultFiltering
{
    /// <summary>
    /// The result holds nothing from outside AI Studio, such as a calculation, so nobody filters it.
    /// </summary>
    NONE,

    /// <summary>
    /// The tool filters its result itself, since only the tool knows which of its fields came from where.
    /// </summary>
    BY_TOOL,

    /// <summary>
    /// The tool executor filters every text of the result for the tool, and the message of an error it throws.
    /// </summary>
    /// <remarks>
    /// For a tool which cannot filter itself, such as a tool a plugin defines. The executor shortens
    /// the result first, then filters it, see ToolResultHostFilter. It drops the attachments of such
    /// a result, see ToolExecutionResult.Attachments: their text would reach the model unfiltered.
    /// </remarks>
    BY_HOST,
}