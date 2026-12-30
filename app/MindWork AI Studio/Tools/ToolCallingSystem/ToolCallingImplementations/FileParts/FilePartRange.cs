namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

/// <summary>
/// A range of units which the content of a part holds, such as the pages 10 to 12 of a PDF file.
/// </summary>
/// <param name="Sheet">The sheet of a workbook, by the name the facts give it, or null for any other file.</param>
/// <param name="From">The first unit of the range.</param>
/// <param name="To">The last unit of the range, which may have arrived in part only.</param>
internal sealed record FilePartRange(string? Sheet, int From, int To);