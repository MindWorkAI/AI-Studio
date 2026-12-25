using System.Text.Json;

using AIStudio.Tools.Tables;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// The arguments with which a model passes a table: its columns with their types, and its rows.
/// </summary>
/// <remarks>
/// The schema and the reader stand together, so that both name the properties alike. The schema asks for every cell as a
/// string, also for a number, since not every provider takes a schema for a list whose values may have several types.
/// What a cell holds follows from the type of its column, see TableCells and ReadRows.
/// </remarks>
internal static class TableArguments
{
    /// <summary>
    /// The argument with the columns.
    /// </summary>
    public const string COLUMNS_ARGUMENT = "columns";

    /// <summary>
    /// The argument with the rows.
    /// </summary>
    public const string ROWS_ARGUMENT = "rows";

    private const string NAME_PROPERTY = "name";
    private const string TYPE_PROPERTY = "type";

    private const string TEXT = "text";
    private const string NUMBER = "number";
    private const string DATE = "date";
    private const string BOOLEAN = "boolean";

    private const string COLUMN_EXPECTATION = $"an object with the string '{NAME_PROPERTY}' and with {TEXT}, {NUMBER}, {DATE}, or {BOOLEAN} as its '{TYPE_PROPERTY}'";
    private const string ROW_EXPECTATION = """a list with one string for each column, e.g., ["2026-12-25", "-1234.5"]""";

    private const int MAX_EXAMPLES = 5;

    private static readonly string[] TYPES = [TEXT, NUMBER, DATE, BOOLEAN];

    /// <summary>
    /// Adds both arguments to the schema of a function.
    /// </summary>
    /// <param name="parameters">The schema.</param>
    public static ToolParameterSchemaBuilder AddTo(ToolParameterSchemaBuilder parameters) => parameters
        .RequiredObjectArray(COLUMNS_ARGUMENT, "The columns of the table, in their order. Their names become the header.", ToolParameterSchemaBuilder.Create()
            .RequiredString(NAME_PROPERTY, "The name of the column in the header: a single line, which may be empty, e.g., above the names of the rows.")
            .RequiredEnum(TYPE_PROPERTY, $"What the cells of the column hold. {NUMBER}: numbers to compute with, such as amounts. {DATE}: days. {BOOLEAN}: true or false. {TEXT}: everything else, also IDs, postal codes, and phone numbers.", TYPES))
        .RequiredStringLists(ROWS_ARGUMENT, """The rows below the header, in their order. Every row is a list with exactly one string for each column, in the order of the columns, e.g., ["2026-12-25", "-1234.5"]. A number has a point before its decimals and no separators between its thousands. A date looks like 2026-12-25. A boolean is true or false. An empty string leaves the cell empty.""");

    /// <summary>
    /// Reads the table.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <returns>The table. It may have no rows.</returns>
    /// <exception cref="ArgumentException">An argument is missing or wrong, or a cell does not fit its column.</exception>
    public static TableData Read(JsonElement arguments)
    {
        var columns = ReadColumns(arguments);
        return new(columns, ReadRows(arguments, columns));
    }

    private static List<TableColumn> ReadColumns(JsonElement arguments)
    {
        var items = ToolArgumentReader.ReadRequiredObjects(arguments, COLUMNS_ARGUMENT, COLUMN_EXPECTATION);
        if (items.Count == 0)
            throw new ArgumentException($"Argument '{COLUMNS_ARGUMENT}' is empty, but a table has at least one column.");

        var columns = new List<TableColumn>(items.Count);
        foreach (var item in items)
        {
            if (!item.TryGetProperty(NAME_PROPERTY, out var nameValue) || !ToolArgumentReader.TryGetText(nameValue, out var name)
                || !item.TryGetProperty(TYPE_PROPERTY, out var typeValue) || !ToolArgumentReader.TryGetText(typeValue, out var typeText) || !TryReadType(typeText, out var type))
                throw new ArgumentException($"Every value of argument '{COLUMNS_ARGUMENT}' must be {COLUMN_EXPECTATION}, but value {columns.Count + 1} was {ToolArgumentReader.Echo(item)}.");

            name = name.Trim();
            if (name.Any(char.IsControl) || !TableCells.HoldsOnlyText(name))
                throw new ArgumentException($"The name of a column must be a single line without control characters, but column {columns.Count + 1} was named '{TableCellReport.Echo(name)}'.");

            columns.Add(new(name, type));
        }

        return columns.Exists(column => column.Name.Length > 0) ? columns : throw new ArgumentException($"Every name in argument '{COLUMNS_ARGUMENT}' is empty, so the table would have no header.");
    }

    private static bool TryReadType(string text, out TableColumnType type)
    {
        TableColumnType? knownType = text.Trim() switch
        {
            TEXT => TableColumnType.TEXT,
            NUMBER => TableColumnType.NUMBER,
            DATE => TableColumnType.DATE,
            BOOLEAN => TableColumnType.BOOLEAN,
            _ => null,
        };

        type = knownType ?? TableColumnType.TEXT;
        return knownType is not null;
    }

    /// <summary>
    /// Reads the rows, and checks every cell against the type of its column.
    /// </summary>
    /// <remarks>
    /// Many models write a number, true, or false without quotes, whatever the schema says. In a column of that type, it
    /// says the same as the string, so its JSON counts as the text of the cell: that keeps every digit, which a double would
    /// not. In a column of texts, it is refused, since 007 has lost its zeros before it gets here. The JSON of anything else,
    /// such as null or a list, fits no column.
    /// </remarks>
    private static List<IReadOnlyList<string>> ReadRows(JsonElement arguments, List<TableColumn> columns)
    {
        var rows = ToolArgumentReader.ReadRequiredLists(arguments, ROWS_ARGUMENT, ROW_EXPECTATION);
        CheckLengths(rows, columns.Count);

        var report = new TableCellReport(columns);
        var checkedRows = new List<IReadOnlyList<string>>(rows.Count);
        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var cells = new string[columns.Count];
            for (var columnIndex = 0; columnIndex < columns.Count; columnIndex++)
            {
                var value = rows[rowIndex][columnIndex];
                var type = columns[columnIndex].Type;
                if (!ToolArgumentReader.TryGetText(value, out var text))
                {
                    text = value.GetRawText();
                    if (type is TableColumnType.TEXT)
                    {
                        report.Add(rowIndex + 1, columnIndex, text, TableCellIssue.NOT_A_TEXT);
                        continue;
                    }
                }

                if (!TableCells.TryRead(type, text, out cells[columnIndex], out var issue))
                    report.Add(rowIndex + 1, columnIndex, text, issue);
            }

            checkedRows.Add(cells);
        }

        report.ThrowIfAny();
        return checkedRows;
    }

    /// <summary>
    /// Checks that every row has one cell for each column.
    /// </summary>
    /// <remarks>
    /// A row which is too short is not filled up: the missing cell may as well be one in the middle, and every cell behind
    /// it would stand in the wrong column.
    /// </remarks>
    private static void CheckLengths(IReadOnlyList<JsonElement> rows, int columnCount)
    {
        var wrongRows = Enumerable.Range(0, rows.Count).Where(index => rows[index].GetArrayLength() != columnCount).ToList();
        if (wrongRows.Count == 0)
            return;

        var examples = string.Join(", ", wrongRows.Take(MAX_EXAMPLES).Select(index => $"row {index + 1} has {rows[index].GetArrayLength()}"));
        var others = wrongRows.Count > MAX_EXAMPLES ? $", and so on for {wrongRows.Count} rows in all" : string.Empty;
        throw new ArgumentException($"Every row must have as many cells as argument '{COLUMNS_ARGUMENT}' has values, i.e., {columnCount}, but {examples}{others}. An empty string leaves a cell empty.");
    }
}