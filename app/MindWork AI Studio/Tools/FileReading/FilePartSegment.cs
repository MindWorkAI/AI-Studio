namespace AIStudio.Tools.FileReading;

/// <summary>
/// The content of one unit of a part of a file, such as one page or one line, as the prompt injection filter released it.
/// </summary>
/// <param name="Content">The content, without a line break at its end.</param>
/// <param name="Unit">The number of the unit, counted as FileFacts.Unit says, or null for a file without units.</param>
/// <param name="SheetName">The sheet of a row, as the facts about the file name it, or null for any other unit.</param>
public sealed record FilePartSegment(string Content, int? Unit, string? SheetName);