namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

/// <summary>
/// The names of the arguments which name a part of a file, or what to search it for.
/// </summary>
/// <remarks>
/// Every tool which reads or searches files in parts names its arguments like this, since their results name them as
/// well: next holds the arguments which go on behind a part, and a hit or an entry of an outline tells where to read.
/// Each tool describes its arguments itself, and names the file in its own way.
/// </remarks>
internal static class FilePartArguments
{
    /// <summary>
    /// The sheet of a workbook, by its name.
    /// </summary>
    public const string SHEET_ARGUMENT = "sheet";

    /// <summary>
    /// The first unit of the part, counted from 1.
    /// </summary>
    public const string FROM_ARGUMENT = "from";

    /// <summary>
    /// The last unit of the part.
    /// </summary>
    public const string TO_ARGUMENT = "to";

    /// <summary>
    /// How many characters to leave out at the start of the first unit.
    /// </summary>
    public const string SKIP_CHARACTERS_ARGUMENT = "skip_characters";

    /// <summary>
    /// The words or phrases to search for.
    /// </summary>
    public const string PHRASES_ARGUMENT = "phrases";

    /// <summary>
    /// How long the name of a sheet may be. A spreadsheet program allows far less, but the facts name a sheet as the
    /// prompt injection filter left it, which may be longer.
    /// </summary>
    public const int MAX_SHEET_CHARACTERS = 500;
}