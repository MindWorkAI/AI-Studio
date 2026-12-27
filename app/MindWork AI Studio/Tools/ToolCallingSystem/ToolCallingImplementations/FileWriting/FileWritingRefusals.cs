using System.Diagnostics;

using AIStudio.Chat;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Tables;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Says why a tool wrote no file, in the same words for every tool which writes files.
/// </summary>
/// <remarks>
/// Each text states what is the case and leaves it to the model what to do about it. The files go by their labels, since
/// the model must not learn a full path, which the message of a system error would hold. The user reads the same text below
/// the answer, and when choosing another folder on the confirmation, so all of them are in the language of the app.
/// </remarks>
internal static class FileWritingRefusals
{
    /// <summary>
    /// How many columns of a table a refusal names at most.
    /// </summary>
    public const int MAX_LISTED_COLUMNS = 50;

    /// <summary>
    /// How much of the name of a column a refusal repeats at most.
    /// </summary>
    public const int MAX_COLUMN_CHARACTERS = 200;

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(FileWritingRefusals).Namespace, nameof(FileWritingRefusals));

    /// <param name="path">The path, as the model wrote it.</param>
    /// <param name="issue">Why it names no file which may be written.</param>
    /// <param name="roots">The folders.</param>
    public static ToolExecutionBlockedException PathNotAllowed(string path, FileWriteTargetIssue issue, FileWriteRootSet roots)
    {
        var writableLabels = string.Join(", ", roots.WritableRoots.Select(root => $"'{root.Label}'"));
        return new(issue switch
        {
            FileWriteTargetIssue.UNKNOWN_FOLDER => string.Format(TB("The path '{0}' does not begin with one of the folders into which the AI may write: {1}."), path, writableLabels),
            FileWriteTargetIssue.READ_ONLY_FOLDER => string.Format(TB("The path '{0}' lies in a folder which the AI may read, but not write into. The AI may write into these folders: {1}."), path, writableLabels),
            FileWriteTargetIssue.INVALID_PATH => string.Format(TB("In the path '{0}', the part behind the name of the folder names no place inside that folder: it is absolute, contains '..', or begins with '~'."), path),
            FileWriteTargetIssue.INVALID_NAME => string.Format(TB("The path '{0}' contains a name which not every system accepts: it contains one of the characters < > : \" | ? *, ends with a dot or a space, or is reserved for a device, such as CON."), path),
            FileWriteTargetIssue.NAME_TOO_LONG => string.Format(TB("The name of the file '{0}' is too long."), path),
            FileWriteTargetIssue.LEADS_OUTSIDE => string.Format(TB("The path '{0}' leads outside of its folder through a link, which AI Studio does not follow."), path),
            FileWriteTargetIssue.NOT_A_FILE => string.Format(TB("The path '{0}' names a folder, not a file."), path),
            FileWriteTargetIssue.FOLDER_IS_A_FILE => string.Format(TB("The path '{0}' leads through a file as if it were a folder."), path),
            FileWriteTargetIssue.LEFT_OUT => string.Format(TB("The path '{0}' is hidden, or excluded in the settings of the tools, so the AI cannot reach it."), path),
            FileWriteTargetIssue.PROTECTED_FOLDER => string.Format(TB("The path '{0}' lies in a folder of AI Studio or of the operating system, into which the AI must not write."), path),
            FileWriteTargetIssue.NONE => throw new UnreachableException($"The path '{path}' names a file, but the file was not returned."),
            _ => throw new UnreachableException($"The path '{path}' names no file, but for no known reason ({issue}).")
        }, FileWritingErrorCodes.PATH_NOT_ALLOWED);
    }

    public static ToolExecutionBlockedException NoFolder() => new(TB("None of the folders into which the AI may write can be reached right now, so AI Studio wrote no file."), FileWritingErrorCodes.PATH_NOT_ALLOWED);

    /// <param name="target">The file.</param>
    /// <param name="freePath">The path of a file next to it which does not exist yet; null when none was found.</param>
    public static ToolExecutionBlockedException Exists(FileWriteTarget target, string? freePath) => new(
        freePath is null
            ? string.Format(TB("The file '{0}' exists already."), target.DisplayPath)
            : string.Format(TB("The file '{0}' exists already, but '{1}' does not exist yet."), target.DisplayPath, freePath),
        FileWritingErrorCodes.EXISTS);

    /// <param name="target">The file.</param>
    /// <param name="isReadingOffered">Whether the AI can read files in this chat.</param>
    public static ToolExecutionBlockedException NotRead(FileWriteTarget target, bool isReadingOffered) => new(
        isReadingOffered
            ? string.Format(TB("The AI has not read the file '{0}' as it is now, so AI Studio did not overwrite it. Otherwise, changes to the file could get lost."), target.DisplayPath)
            : string.Format(TB("The AI has not read the file '{0}' as it is now, so AI Studio did not overwrite it. Otherwise, changes to the file could get lost. The AI cannot read files in this chat, because '{1}' is not selected or not available."), target.DisplayPath, new FilesToolCollection().GetDisplayName()),
        FileWritingErrorCodes.NOT_READ);

    /// <param name="target">The file.</param>
    /// <param name="bytes">How large the file would become.</param>
    /// <param name="maxBytes">How large it may become.</param>
    public static ToolExecutionBlockedException TooLarge(FileWriteTarget target, long bytes, long maxBytes) => new(string.Format(TB("The file '{0}' would take {1}, but the settings of the tools allow at most {2}."), target.DisplayPath, bytes.FileSize(), maxBytes.FileSize()), FileWritingErrorCodes.TOO_LARGE);

    /// <param name="target">The file.</param>
    /// <param name="linuxPackageType">How AI Studio was packaged: a Flatpak writes only where the user let it.</param>
    public static ToolExecutionBlockedException NotWritable(FileWriteTarget target, LinuxPackageType linuxPackageType) => new(
        string.Format(linuxPackageType is LinuxPackageType.FLATPAK
            ? TB("AI Studio could not write the file '{0}'. As a Flatpak, it may write only into the default folder for new files and into folders which were chosen through the folder dialog. Otherwise, the disk may be full, or another program may use the file.")
            : TB("AI Studio could not write the file '{0}'. The file or its folder may be write-protected, the disk may be full, or another program may use the file."), target.DisplayPath),
        FileWritingErrorCodes.NOT_WRITABLE);

    public static ToolExecutionBlockedException Busy(FileWriteTarget target) => new(string.Format(TB("The AI is writing the file '{0}' with another tool call right now."), target.DisplayPath), FileWritingErrorCodes.BUSY);

    public static ToolExecutionBlockedException BudgetExceeded(FileWriteTarget target) => new(string.Format(TB("The AI may write only a limited number and size of files here, and the file '{0}' does not fit into what is left of it."), target.DisplayPath), FileWritingErrorCodes.BUDGET_EXCEEDED);

    public static ToolExecutionBlockedException NotConfirmed(FileWriteTarget target) => new(string.Format(TB("The file '{0}' was created or changed after the call was confirmed, so the confirmation no longer covers it. The file stayed as it is."), target.DisplayPath), FileWritingErrorCodes.NOT_CONFIRMED);

    /// <param name="path">The path, as the model knows it.</param>
    public static ToolExecutionBlockedException NoTextFormat(string path) => new(string.Format(TB("The tool writes plain text only, and a file such as '{0}' contains something else."), path), FileWritingErrorCodes.UNSUPPORTED_FORMAT);

    public static ToolExecutionBlockedException NotText(FileWriteTarget target) => new(string.Format(TB("The existing file '{0}' contains no text in the encoding UTF-8, so nothing was added to it."), target.DisplayPath), FileWritingErrorCodes.NOT_TEXT);

    /// <param name="path">The path, as the model knows it.</param>
    public static ToolExecutionBlockedException NoDocumentFormat(string path) => new(string.Format(TB("The tool writes Word documents (.docx) and OpenDocument texts (.odt), and '{0}' is neither."), path), FileWritingErrorCodes.UNSUPPORTED_FORMAT);

    /// <param name="path">The path, as the model knows it.</param>
    public static ToolExecutionBlockedException NoTableFormat(string path) => new(string.Format(TB("The tool writes tables as Excel files (.xlsx), CSV files (.csv), and TSV files (.tsv), and '{0}' is none of them."), path), FileWritingErrorCodes.UNSUPPORTED_FORMAT);

    /// <param name="target">The file.</param>
    /// <param name="fileColumnCount">How many columns it has.</param>
    /// <param name="fileColumns">The names of the first ones, filtered for prompt injections; null when the model must not learn them.</param>
    /// <param name="columns">The columns of the new rows.</param>
    public static ToolExecutionBlockedException OtherColumns(FileWriteTarget target, int fileColumnCount, IReadOnlyList<string>? fileColumns, IReadOnlyList<TableColumn> columns)
    {
        var mismatch = string.Format(TB("The existing table '{0}' has other columns than the new rows, or the same ones in another order, so nothing was added to it."), target.DisplayPath);
        return new($"{mismatch} {DescribeFileColumns(fileColumns, fileColumnCount)} {DescribeNewColumns(columns)}", FileWritingErrorCodes.TABLE_MISMATCH);
    }

    private static string DescribeFileColumns(IReadOnlyList<string>? names, int count)
    {
        if (names is null)
            return TB("The columns of the file are not named here, since the file belongs to a data source.");

        return count > names.Count
            ? string.Format(TB("The file has {0} columns. The first ones are: {1}."), count, ListNames(names))
            : string.Format(TB("The columns of the file are: {0}."), ListNames(names));
    }

    private static string DescribeNewColumns(IReadOnlyList<TableColumn> columns)
    {
        var names = columns.Take(MAX_LISTED_COLUMNS).Select(column => column.Name).ToList();
        return columns.Count > names.Count
            ? string.Format(TB("The new rows have {0} columns. The first ones are: {1}."), columns.Count, ListNames(names))
            : string.Format(TB("The columns of the new rows are: {0}."), ListNames(names));
    }

    private static string ListNames(IReadOnlyList<string> names) => string.Join(", ", names.Select(name => $"'{name.Shorten(MAX_COLUMN_CHARACTERS)}'"));

    public static ToolExecutionBlockedException UnclosedField(FileWriteTarget target) => new(string.Format(TB("The existing table '{0}' ends in the middle of a field, whose closing quote is missing. New rows would become a part of that field, so nothing was added."), target.DisplayPath), FileWritingErrorCodes.TABLE_MISMATCH);

    public static ToolExecutionBlockedException PandocMissing(FileWriteTarget target) => new(string.Format(TB("AI Studio could not create the document '{0}', because this needs an up-to-date version of Pandoc. Pandoc can be installed on the page 'Information'."), target.DisplayPath), FileWritingErrorCodes.PANDOC_MISSING);

    public static ToolExecutionBlockedException TableNotCreated(FileWriteTarget target) => new(string.Format(TB("AI Studio could not create the table '{0}'. The log of AI Studio tells why."), target.DisplayPath), FileWritingErrorCodes.NOT_CREATED);

    public static ToolExecutionBlockedException NotCreated(FileWriteTarget target) => new(string.Format(TB("AI Studio could not create the document '{0}'. The log of AI Studio tells why."), target.DisplayPath), FileWritingErrorCodes.NOT_CREATED);

    /// <param name="name">The name of the template, as the model wrote it.</param>
    /// <param name="templates">The templates which the tools can fill.</param>
    public static ToolExecutionBlockedException UnknownTemplate(string name, IReadOnlyList<NamedDocumentTemplate> templates) => new(
        templates.Count == 0
            ? string.Format(TB("There is no document template named '{0}', since the settings contain none which the AI can fill."), name)
            : string.Format(TB("There is no document template named '{0}'. The AI can fill these document templates: {1}."), name, string.Join(", ", templates.Select(template => $"'{template.Name}'"))),
        FileWritingErrorCodes.TEMPLATE_INVALID);

    /// <param name="name">The name of the template.</param>
    public static ToolExecutionBlockedException UnreadableTemplate(string name) => new(string.Format(TB("AI Studio cannot read the file of the document template '{0}'. The file may be missing, damaged, or too large for this computer."), name), FileWritingErrorCodes.TEMPLATE_INVALID);
}