namespace AIStudio.Tools.Tables;

/// <summary>
/// What AI Studio knows about the kinds of files which hold a table.
/// </summary>
internal static class TableFileFormatExtensions
{
    extension(TableFileFormat)
    {
        /// <summary>
        /// The format a file has by its name; NONE for one which holds no table.
        /// </summary>
        /// <param name="path">The path of the file.</param>
        public static TableFileFormat OfPath(string path) => Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".csv" => TableFileFormat.CSV,
            ".tsv" => TableFileFormat.TSV,
            ".xlsx" => TableFileFormat.XLSX,
            _ => TableFileFormat.NONE,
        };
    }
}