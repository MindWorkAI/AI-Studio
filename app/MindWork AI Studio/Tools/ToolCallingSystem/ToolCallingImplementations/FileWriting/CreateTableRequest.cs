using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Tables;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// The table the model asked to create, see CreateTableTool.ReadRequest.
/// </summary>
/// <param name="Path">The path, as the model wrote it.</param>
/// <param name="Table">The table; one without columns when the call saves a stored result.</param>
/// <param name="Mode">What to do when the file exists.</param>
/// <param name="Sheet">The name of the sheet in an Excel file; null when the model named none.</param>
internal sealed record CreateTableRequest(string Path, TableData Table, FileWriteMode Mode, string? Sheet)
{
    /// <summary>
    /// The ID of the stored result which goes into the file in place of a table, as the model wrote it, see StoredResultTables;
    /// null when the model passed a table.
    /// </summary>
    public string? StoredResultId { get; init; }
}