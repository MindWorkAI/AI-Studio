using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Tables;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Writes a table into a new Excel file, see WorkbookWriter.
/// </summary>
/// <remarks>
/// Rows are never added to one which exists: it may hold formulas, charts, and formats, all of which would have to stay as
/// they are.
/// </remarks>
internal static class Workbooks
{
    /// <summary>
    /// Checks that an Excel file can hold a table as it is.
    /// </summary>
    /// <remarks>
    /// A table with formulas or input values has to pass this for a file of any kind, since the formulas compute with its
    /// cells and with these values as Excel does.
    /// </remarks>
    /// <param name="table">The table.</param>
    /// <exception cref="ArgumentException">It cannot.</exception>
    public static void Check(TableData table)
    {
        if (!WorkbookCells.HasRoomFor(table.Rows.Count, table.Columns.Count))
            throw new ArgumentException($"The table has {table.Rows.Count} rows and {table.Columns.Count} columns, but an Excel file holds at most {WorkbookCells.MAX_ROWS - 1} rows below the header and {WorkbookCells.MAX_COLUMNS} columns.");

        var longName = table.Columns.FirstOrDefault(column => !WorkbookCells.HoldsName(column.Name));
        if (longName is not null)
            throw new ArgumentException($"The name of a column has at most {WorkbookCells.MAX_CHARACTERS} characters in an Excel file, but '{TableCellReport.Echo(longName.Name)}' has {longName.Name.Length}.");

        var report = new TableCellReport(table.Columns);
        for (var rowIndex = 0; rowIndex < table.Rows.Count; rowIndex++)
        {
            for (var columnIndex = 0; columnIndex < table.Columns.Count; columnIndex++)
            {
                var cell = table.Rows[rowIndex][columnIndex];
                var issue = WorkbookCells.Check(table.Columns[columnIndex].Type, cell);
                if (issue is not TableCellIssue.NONE)
                    report.Add(rowIndex + 1, columnIndex, cell, issue);
            }
        }

        report.ThrowIfAny();
        foreach (var input in table.Inputs)
        {
            var issue = WorkbookCells.Check(input.Type, input.Value);
            if (issue is not TableCellIssue.NONE)
                throw TableCellReport.RefuseInput(input.Name, input.Value, issue);
        }
    }

    /// <summary>
    /// Writes the file.
    /// </summary>
    /// <param name="table">The table, which Check found nothing wrong with.</param>
    /// <param name="mode">What to do when the file exists.</param>
    /// <param name="sheetName">The name of the sheet.</param>
    /// <param name="target">The file.</param>
    /// <param name="description">What the properties of the file say about it; empty for nothing.</param>
    /// <param name="access">Where the tools may write.</param>
    /// <param name="confirmedRequirement">What the user confirmed, see ToolExecutionContext.ConfirmedRequirement.</param>
    /// <param name="logger">Where the errors of the system go.</param>
    /// <param name="token">The cancellation token of the call.</param>
    /// <exception cref="ToolExecutionBlockedException">The file was not written.</exception>
    public static Task<FileWriteOutcome> WriteAsync(ComputedTable table, FileWriteMode mode, string sheetName, FileWriteTarget target, string description, FileWritingAccess access, ToolApprovalRequirement confirmedRequirement, ILogger logger, CancellationToken token) =>
        StagedTables.WriteAsync(stream => WorkbookWriter.Write(stream, table, sheetName, description, DateTime.UtcNow, token), mode, target, access, confirmedRequirement, logger, token);
}