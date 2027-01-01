using System.Globalization;
using System.Runtime.CompilerServices;

using AIStudio.Tools.OpenXml;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Tables;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// The rows of a stored result for a file which a spreadsheet reads.
/// </summary>
/// <remarks>
/// Each pass opens the file of the result anew and reads one row after the other, so the size of the result does not matter.
/// It waits for the disk while it does so: never read the rows on the thread which renders the window.<br/><br/>
///
/// The file may come from a chat which somebody imported, so its values are not trusted: what is no number becomes a text,
/// also when it begins like a formula.
/// </remarks>
/// <param name="content">The result.</param>
/// <param name="isExact">Whether the exact values come as texts, rather than the decimals as numbers. Where a decimal is missing, the exact value takes its place.</param>
/// <param name="forWorkbook">Whether the rows go into an Excel file, which cannot hold every value as it is.</param>
internal sealed class StoredResultRows(StoredResultContent content, bool isExact, bool forWorkbook) : ITableRows
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(StoredResultRows).Namespace, nameof(StoredResultRows));

    /// <summary>
    /// Whether every column of the result becomes two, one for the real and one for the imaginary part.
    /// </summary>
    private readonly bool splitsNumbers = content.HasComplexNumbers && !isExact;

    /// <inheritdoc />
    public IReadOnlyList<TableColumn> Columns => field ??= [..this.CreateColumns()];

    /// <inheritdoc />
    public int RowCount => content.Header.RowCount;

    /// <inheritdoc />
    public IEnumerable<IReadOnlyList<TableCell>> ReadRows(CancellationToken token) => this.ReadRowsAsync(token).ToBlockingEnumerable(token);

    private async IAsyncEnumerable<IReadOnlyList<TableCell>> ReadRowsAsync([EnumeratorCancellation] CancellationToken token)
    {
        await using var reader = await content.Store.OpenAsync(content.Result, token);
        await foreach (var row in reader.ReadRowsAsync(token))
        {
            var cells = new List<TableCell>(this.Columns.Count);
            for (var index = 0; index < content.Header.ColumnCount; index++)
                this.AddCells(cells, row, index);

            yield return cells;
        }
    }

    private IEnumerable<TableColumn> CreateColumns()
    {
        if (content.Header.Kind is CalculationResultKind.TABLE)
        {
            foreach (var column in content.Header.TableColumns)
                yield return column with { Name = OpenXmlText.XmlSafe(column.Name) };

            yield break;
        }

        for (var number = 1; number <= content.Header.ColumnCount; number++)
        {
            var name = content.Header.Kind is CalculationResultKind.VECTOR ? TB("Value") : number.ToString(CultureInfo.InvariantCulture);
            if (this.splitsNumbers)
            {
                yield return new(string.Format(TB("{0} (real part)"), name), TableColumnType.NUMBER);
                yield return new(string.Format(TB("{0} (imaginary part)"), name), TableColumnType.NUMBER);
            }
            else
                yield return new(name, isExact ? TableColumnType.TEXT : TableColumnType.NUMBER);
        }
    }

    private void AddCells(List<TableCell> cells, CalculationResultRow row, int index)
    {
        if (row.Cells is { } cellsOfTable)
            cells.Add(this.ToCell(this.Columns[index].Type, cellsOfTable[index], keepsAllDigits: false, this.Columns[index].Format));
        else if (isExact)
            cells.Add(this.ToCell(TableColumnType.TEXT, row.Exact?[index], keepsAllDigits: true));
        else
        {
            var value = row.DecimalOrExactAt(index);
            var keepsAllDigits = row.Decimals?[index] is null;
            if (!this.splitsNumbers)
                cells.Add(this.ToCell(TableColumnType.NUMBER, value, keepsAllDigits));
            else if (value is not null && StoredResultContent.TrySplit(value, out var real, out var imaginary))
            {
                cells.Add(this.ToCell(TableColumnType.NUMBER, real, keepsAllDigits));
                cells.Add(this.ToCell(TableColumnType.NUMBER, imaginary, keepsAllDigits));
            }
            else
            {
                cells.Add(this.ToCell(TableColumnType.NUMBER, value, keepsAllDigits));
                cells.Add(new(TableColumnType.NUMBER, string.Empty));
            }
        }
    }

    /// <summary>
    /// Turns a value into a cell which the file can hold. What the type of the column does not allow becomes a text.
    /// </summary>
    /// <remarks>
    /// Every text fits into a cell of an Excel file, since CalculationResultLimits.MAX_TEXT_LENGTH is shorter than what one holds.
    /// </remarks>
    /// <param name="type">What the column holds.</param>
    /// <param name="value">The value; null when it is missing.</param>
    /// <param name="keepsAllDigits">Whether a number with more digits than Excel keeps becomes a text as well, since it is exact.</param>
    /// <param name="format">How an Excel file shows the number; null leaves that to the spreadsheet.</param>
    private TableCell ToCell(TableColumnType type, string? value, bool keepsAllDigits, TableNumberFormat? format = null)
    {
        if (string.IsNullOrEmpty(value))
            return new(type, string.Empty);

        if (type is TableColumnType.TEXT || !TableCells.TryRead(type, value, out var cell, out _) || TableCells.IsFormula(type, cell))
            return new(TableColumnType.TEXT, OpenXmlText.XmlSafe(value));

        var issue = forWorkbook ? WorkbookCells.Check(type, cell) : TableCellIssue.NONE;
        return issue is TableCellIssue.NONE || (issue is TableCellIssue.TOO_MANY_DIGITS && !keepsAllDigits)
            ? new(type, cell, Format: format)
            : new(TableColumnType.TEXT, cell);
    }
}