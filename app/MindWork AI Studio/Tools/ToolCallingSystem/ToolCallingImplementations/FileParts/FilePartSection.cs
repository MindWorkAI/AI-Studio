namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

/// <summary>
/// A section of the content of a part of a file, as the model reads it in the result of a tool: the units of one range,
/// such as the rows of one sheet of a workbook.
/// </summary>
/// <param name="Range">The range of units the section holds, or null for a file without units, such as a web page.</param>
/// <param name="Text">The text of the section, as FilePartText.Write puts it.</param>
internal sealed record FilePartSection(FilePartRange? Range, string Text);