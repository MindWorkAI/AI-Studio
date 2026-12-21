namespace AIStudio.Tools.FileReading;

/// <summary>
/// The part of a file to read, see RustService.ReadFilePartAsync.
/// </summary>
/// <remarks>
/// The units depend on the format of the file, see FileReadUnit: pages of a PDF, slides of a presentation, rows of a
/// sheet, or lines of a text. A file without units, such as a web page, only knows SkipCharacters.
/// </remarks>
/// <param name="From">The first unit of the part, counted from 1, or null to start at the beginning of the file.</param>
/// <param name="To">The last unit of the part, or null to read on to the end of the file.</param>
/// <param name="Sheet">The sheet of a workbook, by the name the facts about the file give it, or null for every sheet from the first on.</param>
/// <param name="SkipCharacters">How many characters at the start of the part were received already, see FilePart.RestOfPart.</param>
/// <param name="WithFirstLine">Whether the first line or row of the file comes along when the part starts later, since it usually names the columns.</param>
public sealed record FilePartRequest(int? From = null, int? To = null, string? Sheet = null, int SkipCharacters = 0, bool WithFirstLine = false);