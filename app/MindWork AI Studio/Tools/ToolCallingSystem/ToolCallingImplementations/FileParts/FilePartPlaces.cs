using AIStudio.Tools.FileReading;
using AIStudio.Tools.RAG;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

/// <summary>
/// Names in a passage where in its file it stands, so that the user finds the place below the answer.
/// </summary>
internal static class FilePartPlaces
{
    /// <param name="passage">The passage, whose text comes from a file.</param>
    extension(SourcePassage passage)
    {
        /// <summary>
        /// The passage with the pages, slides, rows, or lines it holds.
        /// </summary>
        /// <remarks>
        /// The rows of a workbook start anew in every sheet, so a passage of rows names its sheet, and its ChunkNumber
        /// counts the sheets from one: the sheets then follow the order of the file.
        /// </remarks>
        /// <param name="facts">The facts about the file.</param>
        /// <param name="range">The range of units the text comes from, or null when the file has no units.</param>
        /// <returns>The passage, without a place when the file has no units, such as a web page.</returns>
        public SourcePassage At(FileFacts facts, FilePartRange? range)
        {
            if (range is null || !facts.Unit.HasUnits)
                return passage;

            int? end = range.To > range.From ? range.To : null;
            return facts.Unit switch
            {
                FileReadUnit.PAGE or FileReadUnit.ESTIMATED_PAGE => passage with { PageNumber = range.From, EndPageNumber = end },
                FileReadUnit.SLIDE => passage with { StartSlide = range.From, EndSlide = end },
                FileReadUnit.ROW => passage with { SheetName = range.Sheet, StartRow = range.From, EndRow = end, ChunkNumber = SheetNumberOf(facts, range.Sheet) },
                _ => passage with { StartLine = range.From, EndLine = end },
            };
        }
    }

    /// <summary>
    /// Which sheet of a workbook a sheet is, counted from one, or null when the facts do not name it.
    /// </summary>
    private static int? SheetNumberOf(FileFacts facts, string? sheet)
    {
        if (sheet is null)
            return null;

        for (var index = 0; index < facts.SheetNames.Count; index++)
            if (string.Equals(facts.SheetNames[index], sheet, StringComparison.Ordinal))
                return index + 1;

        return null;
    }
}