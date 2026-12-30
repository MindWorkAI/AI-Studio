using System.Text;

using AIStudio.Tools.FileWriting;

namespace AIStudio.Tools.Tables;

/// <summary>
/// How a CSV or TSV file writes a table: what separates its columns, its decimals, and its rows.
/// </summary>
/// <param name="Separator">The character between two columns.</param>
/// <param name="DecimalMark">The character before the decimals of a number. It has to fit the separator: German Excel, which splits at semicolons, reads 3.5 as a date.</param>
/// <param name="RowEnd">The line break behind each row.</param>
internal sealed record TableTextFormat(char Separator, char DecimalMark, string RowEnd)
{
    /// <summary>
    /// The separator of every TSV file.
    /// </summary>
    public const char TAB = '\t';

    /// <summary>
    /// The characters which may connect a number with what follows it in a formula.
    /// </summary>
    private const string OPERATORS = "+-*/^&=<>%";

    /// <summary>
    /// The format of a new file.
    /// </summary>
    /// <param name="isTabSeparated">Whether it is a TSV file.</param>
    /// <param name="ietfTag">The IETF tag of the language whose spreadsheets shall read the file, see CsvWriter.SeparatorFor.</param>
    public static TableTextFormat ForNewFile(bool isTabSeparated, string ietfTag) => Of(isTabSeparated ? TAB : CsvWriter.SeparatorFor(ietfTag), CsvWriter.ROW_END, ietfTag);

    /// <summary>
    /// The format of a file which exists.
    /// </summary>
    /// <param name="separator">Its separator.</param>
    /// <param name="rowEnd">The line break behind its rows.</param>
    /// <param name="ietfTag">The IETF tag of the language, which decides about the decimals where the separator says nothing about them.</param>
    public static TableTextFormat Of(char separator, string rowEnd, string ietfTag)
    {
        var separatorOfNumbers = separator is TAB ? CsvWriter.SeparatorFor(ietfTag) : separator;
        return new(separator, separatorOfNumbers is ';' ? ',' : '.', rowEnd);
    }

    /// <summary>
    /// Writes a table.
    /// </summary>
    /// <remarks>
    /// Dates stay as they are, since every spreadsheet reads 2026-12-25 as a date, whatever its language. In place of a
    /// formula stands its result: a spreadsheet would read the formula in its own language, and any other program not at all.
    /// The file cannot tell how to show a number either, so a computed one has the decimals of its format, but neither
    /// separators between its thousands nor a currency.
    /// </remarks>
    /// <param name="table">The table.</param>
    /// <param name="withHeader">Whether the names of the columns come first; not for rows which are added to a file.</param>
    public TableText Write(ITableRows table, bool withHeader) => this.WriteBlocks(table, withHeader, int.MaxValue, CancellationToken.None).Single();

    /// <summary>
    /// Writes a table into a new file, which then holds what TableText.Guarded has for the whole table.
    /// </summary>
    /// <remarks>
    /// Only a part of the text is in memory at any time.
    /// </remarks>
    /// <param name="writer">Where the text goes.</param>
    /// <param name="table">The table.</param>
    /// <param name="blockCharacters">How many characters come together, before they go into the file with the end of the row.</param>
    /// <param name="token">The cancellation token.</param>
    public void WriteFile(TextWriter writer, ITableRows table, int blockCharacters, CancellationToken token)
    {
        var end = new CsvTextEnd();
        foreach (var block in this.WriteBlocks(table, withHeader: true, blockCharacters, token))
        {
            writer.Write(end.Continue(block, this.RowEnd));

            // CsvWriter.GuardFormulas looks for the fields of a whole text before it adds any guard, so the text counts
            // without them here as well:
            end.Read(block.Rows);
        }
    }

    /// <summary>
    /// Writes a table in blocks of whole rows, at least one.
    /// </summary>
    private IEnumerable<TableText> WriteBlocks(ITableRows table, bool withHeader, int blockCharacters, CancellationToken token)
    {
        var text = new StringBuilder();
        var checkedRowStarts = new HashSet<int>();
        if (withHeader)
            this.AppendRow(text, checkedRowStarts, [..table.Columns.Select(column => column.Name)], startsWithNumber: false);

        foreach (var cells in table.ReadRows(token))
        {
            if (text.Length >= blockCharacters)
            {
                yield return new(text.ToString(), checkedRowStarts);
                text.Clear();
                checkedRowStarts = [];
            }

            var types = new TableColumnType[cells.Count];
            var fields = new string[cells.Count];
            for (var index = 0; index < fields.Length; index++)
            {
                var cell = cells[index];
                types[index] = cell.Type;
                fields[index] = cell.Type is TableColumnType.NUMBER ? cell.RoundedText.Replace('.', this.DecimalMark) : cell.Text;
            }

            var start = Array.FindIndex(fields, field => field.Length > 0);
            var startsWithNumber = start >= 0 && types[start] is TableColumnType.NUMBER;
            if (startsWithNumber && fields[start].StartsWith('-'))
                this.SeparateFromNumber(types, fields, start + 1);

            this.AppendRow(text, checkedRowStarts, fields, startsWithNumber);
        }

        yield return new(text.ToString(), checkedRowStarts);
    }

    /// <summary>
    /// Adds a row to the text, and notes when it begins with something which has to stay as it is.
    /// </summary>
    /// <remarks>
    /// This holds for a number, and for the tab behind an empty cell: a spreadsheet which splits the file elsewhere would
    /// see a field which starts with it, so an apostrophe would appear in the empty cell.
    /// </remarks>
    private void AppendRow(StringBuilder text, HashSet<int> checkedRowStarts, string[] fields, bool startsWithNumber)
    {
        var row = CsvWriter.ToRow(this.Separator, fields);
        if (startsWithNumber || (row.StartsWith(TAB) && !CsvWriter.StartsLikeFormula(row.AsSpan().TrimStart())))
            checkedRowStarts.Add(text.Length);

        text.Append(row).Append(this.RowEnd);
    }

    /// <summary>
    /// Guards the text behind the number at the beginning of a row, which itself gets no guard.
    /// </summary>
    /// <remarks>
    /// A spreadsheet which splits the file elsewhere may compute both together, e.g., -12 and 5+A1 as -12,5+A1. Behind a
    /// separator, only digits or an operator can go on with the number, never a letter; behind a semicolon, nothing can.
    /// And without a letter anywhere, a formula reaches nothing, see CsvWriter.GuardFormulas. A text which starts like a
    /// formula gets its guard anyway.
    /// </remarks>
    private void SeparateFromNumber(TableColumnType[] types, string[] fields, int position)
    {
        var next = Array.FindIndex(fields, position, field => field.Length > 0);
        if (this.Separator is ';' || next < 0 || types[next] is not TableColumnType.TEXT)
            return;

        var field = fields[next];
        var start = field.AsSpan().TrimStart();
        if (!start.IsEmpty && !char.IsLetter(start[0]) && !CsvWriter.StartsLikeFormula(field) && start.IndexOfAny(OPERATORS) >= 0 && field.Any(char.IsLetter))
            fields[next] = $"'{field}";
    }
}