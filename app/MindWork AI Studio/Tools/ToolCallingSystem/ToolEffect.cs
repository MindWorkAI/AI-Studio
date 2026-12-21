namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What a tool does to the data it reaches: only read it, or change it as well.
/// </summary>
/// <remarks>
/// A tool which comes from outside the app, such as one a plugin defines, declares its effect.
/// The declaration is a promise of its author, not a guarantee: the host checks each operation of
/// such a tool on its own and blocks a change made by a tool which declared to read only.
/// </remarks>
public enum ToolEffect
{
    /// <summary>
    /// The tool only reads data.
    /// </summary>
    READ,

    /// <summary>
    /// The tool may change or delete data, too.
    /// </summary>
    WRITE,
}