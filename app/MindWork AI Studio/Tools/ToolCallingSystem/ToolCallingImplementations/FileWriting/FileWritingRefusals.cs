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
/// the model must not learn a full path, which the message of a system error would hold. What is wrong with the arguments
/// of the model is said in English, like everywhere else; what the computer does not allow concerns the user, who reads
/// it below the answer.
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
            FileWriteTargetIssue.UNKNOWN_FOLDER => $"The path '{path}' begins with the label of none of the folders which may be written into: {writableLabels}.",
            FileWriteTargetIssue.READ_ONLY_FOLDER => $"The path '{path}' lies in a folder which may be read, but not written into. Files go into these folders: {writableLabels}.",
            FileWriteTargetIssue.INVALID_PATH => $"The part of '{path}' behind the label is no path inside the folder: it is absolute, holds a '..', or begins with '~'.",
            FileWriteTargetIssue.INVALID_NAME => $"The path '{path}' holds a name which not every system accepts: it holds one of the characters < > : \" | ? *, ends with a dot or a space, or is reserved for a device, such as CON.",
            FileWriteTargetIssue.NAME_TOO_LONG => $"The name of the file '{path}' is too long.",
            FileWriteTargetIssue.LEADS_OUTSIDE => $"The path '{path}' leads outside of its folder through a link, which the tool does not follow.",
            FileWriteTargetIssue.NOT_A_FILE => $"The path '{path}' names a folder, not a file.",
            FileWriteTargetIssue.FOLDER_IS_A_FILE => $"The path '{path}' leads through a file as if it were a folder.",
            FileWriteTargetIssue.LEFT_OUT => $"The path '{path}' is hidden, or excluded in the settings of the tools, so it stays out of reach.",
            FileWriteTargetIssue.PROTECTED_FOLDER => $"The path '{path}' lies in a folder of AI Studio or of the operating system, where the tools write nothing.",
            FileWriteTargetIssue.NONE => throw new UnreachableException($"The path '{path}' names a file, but the file was not returned."),
            _ => throw new UnreachableException($"The path '{path}' names no file, but for no known reason ({issue}).")
        }, FileWritingErrorCodes.PATH_NOT_ALLOWED);
    }

    public static ToolExecutionBlockedException NoFolder() => new(TB("None of the folders into which the AI may write can be reached right now, so AI Studio wrote no file."), FileWritingErrorCodes.PATH_NOT_ALLOWED);

    /// <param name="target">The file.</param>
    /// <param name="freePath">The path of a file next to it which does not exist yet; null when none was found.</param>
    public static ToolExecutionBlockedException Exists(FileWriteTarget target, string? freePath) => new(
        freePath is null ? $"The file '{target.DisplayPath}' exists already." : $"The file '{target.DisplayPath}' exists already. No file exists at '{freePath}'.",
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
    public static ToolExecutionBlockedException TooLarge(FileWriteTarget target, long bytes, long maxBytes) => new($"The file '{target.DisplayPath}' would take {bytes.FileSize()}, but the settings of the tools allow at most {maxBytes.FileSize()}.", FileWritingErrorCodes.TOO_LARGE);

    /// <param name="target">The file.</param>
    /// <param name="linuxPackageType">How AI Studio was packaged: a Flatpak writes only where the user let it.</param>
    public static ToolExecutionBlockedException NotWritable(FileWriteTarget target, LinuxPackageType linuxPackageType) => new(
        string.Format(linuxPackageType is LinuxPackageType.FLATPAK
            ? TB("AI Studio could not write the file '{0}'. As a Flatpak, it may write only into the default folder for new files and into folders which were chosen through the folder dialog. Otherwise, the disk may be full, or another program may use the file.")
            : TB("AI Studio could not write the file '{0}'. The file or its folder may be write-protected, the disk may be full, or another program may use the file."), target.DisplayPath),
        FileWritingErrorCodes.NOT_WRITABLE);

    public static ToolExecutionBlockedException Busy(FileWriteTarget target) => new($"Another tool call writes the file '{target.DisplayPath}' right now.", FileWritingErrorCodes.BUSY);

    public static ToolExecutionBlockedException BudgetExceeded(FileWriteTarget target) => new($"The file '{target.DisplayPath}' does not fit into what is left of the number and the size of the files this work may write.", FileWritingErrorCodes.BUDGET_EXCEEDED);

    public static ToolExecutionBlockedException NotConfirmed(FileWriteTarget target) => new($"The file '{target.DisplayPath}' was created or changed after the user confirmed the call, so the confirmation no longer covers it. The file stayed as it is.", FileWritingErrorCodes.NOT_CONFIRMED);

    /// <param name="path">The path, as the model knows it.</param>
    public static ToolExecutionBlockedException NoTextFormat(string path) => new($"The tool writes plain text only, and a file such as '{path}' holds something else.", FileWritingErrorCodes.UNSUPPORTED_FORMAT);

    public static ToolExecutionBlockedException NotText(FileWriteTarget target) => new($"The existing file '{target.DisplayPath}' holds no text in UTF-8, so nothing was added to it.", FileWritingErrorCodes.NOT_TEXT);

    /// <param name="path">The path, as the model knows it.</param>
    public static ToolExecutionBlockedException NoDocumentFormat(string path) => new($"The tool writes Word documents (.docx) and OpenDocument texts (.odt), and '{path}' is neither.", FileWritingErrorCodes.UNSUPPORTED_FORMAT);

    /// <param name="path">The path, as the model knows it.</param>
    public static ToolExecutionBlockedException NoTableFormat(string path) => new($"The tool writes tables as Excel files (.xlsx), CSV files (.csv), and TSV files (.tsv), and '{path}' is none of them.", FileWritingErrorCodes.UNSUPPORTED_FORMAT);

    /// <param name="target">The file.</param>
    /// <param name="fileColumnCount">How many columns it has.</param>
    /// <param name="fileColumns">The names of the first ones, filtered for prompt injections; null when the model must not learn them.</param>
    /// <param name="columns">The columns of the new rows.</param>
    public static ToolExecutionBlockedException OtherColumns(FileWriteTarget target, int fileColumnCount, IReadOnlyList<string>? fileColumns, IReadOnlyList<TableColumn> columns)
    {
        var fileColumnsText = fileColumns is null
            ? "The columns of the file stay unnamed here, since it lies in a data source of the user."
            : $"The columns of the file are {ListColumns(fileColumns, fileColumnCount)}.";

        var newColumnsText = $"The columns of the new rows are {ListColumns([..columns.Take(MAX_LISTED_COLUMNS).Select(column => column.Name)], columns.Count)}.";
        return new($"The existing table '{target.DisplayPath}' has other columns than the new rows, or the same ones in another order, so nothing was added to it. {fileColumnsText} {newColumnsText}", FileWritingErrorCodes.TABLE_MISMATCH);
    }

    public static ToolExecutionBlockedException UnclosedField(FileWriteTarget target) => new($"The existing table '{target.DisplayPath}' ends in the middle of a field, whose closing quote is missing. New rows would become a part of that field, so nothing was added.", FileWritingErrorCodes.TABLE_MISMATCH);

    private static string ListColumns(IReadOnlyList<string> names, int count)
    {
        var listed = string.Join(", ", names.Select(name => $"'{name.Shorten(MAX_COLUMN_CHARACTERS)}'"));
        return count > names.Count ? $"{listed}, and {count - names.Count} more" : listed;
    }

    public static ToolExecutionBlockedException PandocMissing(FileWriteTarget target) => new(string.Format(TB("AI Studio could not create the document '{0}', because this needs an up-to-date version of Pandoc. Pandoc can be installed on the page 'Information'."), target.DisplayPath), FileWritingErrorCodes.PANDOC_MISSING);

    public static ToolExecutionBlockedException TableNotCreated(FileWriteTarget target) => new(string.Format(TB("AI Studio could not create the table '{0}'. The log of AI Studio tells why."), target.DisplayPath), FileWritingErrorCodes.NOT_CREATED);

    public static ToolExecutionBlockedException NotCreated(FileWriteTarget target) => new(string.Format(TB("AI Studio could not create the document '{0}'. The log of AI Studio tells why."), target.DisplayPath), FileWritingErrorCodes.NOT_CREATED);

    /// <param name="name">The name of the template, as the model wrote it.</param>
    /// <param name="templates">The templates which the tools can fill.</param>
    public static ToolExecutionBlockedException UnknownTemplate(string name, IReadOnlyList<NamedDocumentTemplate> templates) => new(
        templates.Count == 0
            ? $"There is no document template '{name}', since the settings hold none which the tools can fill."
            : $"There is no document template '{name}'. The document templates are: {string.Join(", ", templates.Select(template => $"'{template.Name}'"))}.",
        FileWritingErrorCodes.TEMPLATE_INVALID);

    /// <param name="name">The name of the template.</param>
    public static ToolExecutionBlockedException UnreadableTemplate(string name) => new(string.Format(TB("AI Studio cannot read the file of the document template '{0}'. The file may be missing, damaged, or too large for this computer."), name), FileWritingErrorCodes.TEMPLATE_INVALID);
}