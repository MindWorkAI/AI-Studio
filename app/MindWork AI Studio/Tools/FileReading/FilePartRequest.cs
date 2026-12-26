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
/// <param name="WithFormulas">Whether the formulas of a workbook come along, see FilePart.Formulas. The content holds their results either way.</param>
public sealed record FilePartRequest(int? From = null, int? To = null, string? Sheet = null, int SkipCharacters = 0, bool WithFirstLine = false, bool WithFormulas = false)
{
    /// <summary>
    /// The request which reads on from a unit of this part, behind the characters of it which arrived already.
    /// </summary>
    /// <remarks>
    /// The runtime counts the characters to skip from the start of the part, in UTF-16 code units of the content as its
    /// filter released it, see skip_characters in runtime/src/file_data/query.rs. A part which goes on inside the unit it
    /// started in therefore skips what this request skipped already as well. A workbook goes on in the sheet named: each
    /// sheet numbers its rows from 1, so the unit alone does not tell where, and the runtime then reads only that sheet.
    /// </remarks>
    /// <param name="unit">The unit to go on at.</param>
    /// <param name="sheet">The sheet of the unit, by the name the facts give it or as this request names it, or null for a file without sheets.</param>
    /// <param name="receivedOfUnit">How many characters of the unit arrived already.</param>
    /// <param name="firstSheet">The first sheet of the file, where a request without a sheet starts, or null for a file without sheets.</param>
    /// <returns>The request for the rest.</returns>
    public FilePartRequest ContinuedAt(int unit, string? sheet, int receivedOfUnit, string? firstSheet)
    {
        var skippedBefore = unit == (this.From ?? 1) && sheet == (this.Sheet ?? firstSheet) ? this.SkipCharacters : 0;
        return this with { From = unit, Sheet = sheet, SkipCharacters = skippedBefore + receivedOfUnit };
    }
}