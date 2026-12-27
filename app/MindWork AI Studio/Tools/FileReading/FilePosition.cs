namespace AIStudio.Tools.FileReading;

/// <summary>
/// A place in the text of a file, where a part of it may begin or end.
/// </summary>
/// <remarks>
/// Counted as FilePartRequest counts, so two places compare in the order in which a file is read.
/// </remarks>
/// <param name="SheetIndex">The sheet of a workbook, counted from 0; 0 for any other file.</param>
/// <param name="Unit">The unit within the sheet or the file, counted from 1, see FileReadUnit; 1 for a file without units.</param>
/// <param name="SkippedCharacters">How many characters from the start of the unit on lie before the place, see FilePartRequest.SkipCharacters.</param>
public readonly record struct FilePosition(int SheetIndex, int Unit, int SkippedCharacters) : IComparable<FilePosition>
{
    /// <summary>
    /// The beginning of every file.
    /// </summary>
    public static readonly FilePosition START = new(0, 1, 0);

    /// <inheritdoc />
    public int CompareTo(FilePosition other) => (this.SheetIndex, this.Unit, this.SkippedCharacters).CompareTo((other.SheetIndex, other.Unit, other.SkippedCharacters));
}