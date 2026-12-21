namespace AIStudio.Tools.FileReading;

/// <summary>
/// What the runtime knows about a file before it reads its content.
/// </summary>
/// <param name="Format">The format the runtime reads the file as, such as "pdf" or "csv".</param>
/// <param name="Unit">What a part of the file counts.</param>
/// <param name="UnitCount">How many units the file holds, where the runtime knows that without reading the file to its end, as for the pages of a PDF.</param>
/// <param name="SheetNames">The names of the sheets of a workbook, as the prompt injection filter left them, or none for any other file.</param>
public sealed record FileFacts(string Format, FileReadUnit Unit, int? UnitCount, IReadOnlyList<string> SheetNames);