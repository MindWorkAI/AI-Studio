using System.Text.Json;

using AIStudio.Tools.Tables;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// The arguments with which a model passes a table: its columns with their types, its rows, and the values its formulas use.
/// </summary>
/// <remarks>
/// The schema and the reader stand together, so that both name the properties alike. The schema asks for every cell as a
/// string, also for a number, since not every provider takes a schema for a list whose values may have several types.
/// What a cell holds follows from the type of its column, see TableCells and TryReadCell. Whether a formula can be computed
/// shows later, see TableComputation.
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

    /// <summary>
    /// The argument with the values which the formulas use by their names.
    /// </summary>
    public const string INPUTS_ARGUMENT = "inputs";

    /// <summary>
    /// What leaving that argument out does, completing "Leave it out ...".
    /// </summary>
    private const string WITHOUT_INPUTS = "when the formulas use nothing but the cells of the table";

    private const string NAME_PROPERTY = "name";
    private const string TYPE_PROPERTY = "type";
    private const string VALUE_PROPERTY = "value";
    private const string FORMAT_PROPERTY = "format";

    private const string TEXT = "text";
    private const string NUMBER = "number";
    private const string DATE = "date";
    private const string BOOLEAN = "boolean";
    private const string FORMULA = "formula";

    private const string COLUMN_EXPECTATION = $"an object with the string '{NAME_PROPERTY}' and with {TEXT}, {NUMBER}, {DATE}, {BOOLEAN}, or {FORMULA} as its '{TYPE_PROPERTY}'";
    private const string ROW_EXPECTATION = $"a whole row, i.e., a list with one string for each column, such as {EXAMPLE_ROWS} for two rows of two columns";

    private const string INPUT_EXPECTATION = $"an object with the strings '{NAME_PROPERTY}', which is not empty, and '{VALUE_PROPERTY}', and with {TEXT}, {NUMBER}, {DATE}, or {BOOLEAN} as its '{TYPE_PROPERTY}'";

    /// <summary>
    /// Two rows: with a single one, a model may take the list of the rows for the row itself.
    /// </summary>
    private const string EXAMPLE_ROWS = """[["Berlin", "-1234.5"], ["Paris", "9"]]""";

    /// <summary>
    /// Which formats there are, see TableNumberFormat.TryRead.
    /// </summary>
    private const string FORMAT_RULE = """A format is 0 or #,##0, followed by a point and up to 10 zeros when the numbers have decimals. A % may stand behind it, E+00 behind one which begins with 0, or a currency before or behind it, as its sign or as its code of three capital letters in quotes: 0, 0.00, #,##0.00, 0.0%, 0.00E+00, #,##0.00 €, $#,##0.00, or #,##0.00 "CHF". An empty string stands for no format.""";

    private const int MAX_EXAMPLES = 5;

    private static readonly string[] COLUMN_TYPES = [TEXT, NUMBER, DATE, BOOLEAN, FORMULA];

    private static readonly string[] INPUT_TYPES = [TEXT, NUMBER, DATE, BOOLEAN];

    /// <summary>
    /// Adds the arguments to the schema of a function.
    /// </summary>
    /// <param name="parameters">The schema.</param>
    public static ToolParameterSchemaBuilder AddTo(ToolParameterSchemaBuilder parameters) => parameters
        .RequiredObjectArray(COLUMNS_ARGUMENT, "The columns of the table, in their order. Their names become the header.", ToolParameterSchemaBuilder.Create()
            .RequiredString(NAME_PROPERTY, "The name of the column in the header: a single line, which may be empty, e.g., above the names of the rows.")
            .RequiredEnum(TYPE_PROPERTY, $"What the cells of the column hold. {NUMBER}: numbers to compute with, such as amounts. {DATE}: days. {BOOLEAN}: true or false. {FORMULA}: formulas whose results are texts. {TEXT}: everything else, also IDs, postal codes, and phone numbers.", COLUMN_TYPES)
            .RequiredString(FORMAT_PROPERTY, $"How a spreadsheet shows the numbers in a column of the type {NUMBER} or {FORMULA}, written as in Excel: #,##0.00 €, $#,##0.00, or #,##0.00 \"CHF\" for money, 0.0% for percentages, which the cells hold as 0.035, 0.00E+00 for very large or small numbers, or as many decimals as the numbers need, e.g., 0 or 0.000. The cells keep all digits. An empty string leaves it to the spreadsheet; it is the only choice for a column of any other type."))
        .RequiredStringLists(ROWS_ARGUMENT, $"The rows below the header, in their order. Every row is a list of its own with exactly one string for each column, in the order of the columns, e.g., {EXAMPLE_ROWS} for two rows of two columns. A number has a point before its decimals and no separators between its thousands. A date looks like 2026-12-25. A boolean is true or false. An empty string leaves the cell empty. In a column of any type but text, a cell may hold a formula instead, e.g., =B2*C2, in which row 1 is the header and the first of these rows is row 2.")
        .OptionalObjectArray(INPUTS_ARGUMENT, "Optional: values which formulas use by their names, and which the user may want to change, such as an interest rate. An Excel file holds them on a sheet of their own. A CSV or TSV file does not hold them, only the results of the formulas.", ToolParameterSchemaBuilder.Create()
            .RequiredString(NAME_PROPERTY, "The name, which the formulas use in place of a cell, e.g., =B2*InterestRate. It begins with a letter, holds only letters, digits, and underscores, and does not look like a cell, such as Q1.")
            .RequiredEnum(TYPE_PROPERTY, "What the value is, as for a column.", INPUT_TYPES)
            .RequiredString(VALUE_PROPERTY, "The value, written like a cell of that type. It is neither empty nor a formula.")
            .RequiredString(FORMAT_PROPERTY, $"How a spreadsheet shows a value of the type {NUMBER}, as for a column. An empty string leaves it to the spreadsheet; it is the only choice for a value of any other type."));

    /// <summary>
    /// Reads the table.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <returns>The table. It may have no rows.</returns>
    /// <exception cref="ArgumentException">An argument is missing or wrong, or a cell does not fit its column.</exception>
    public static TableData Read(JsonElement arguments)
    {
        var columns = ReadColumns(arguments);
        return new(columns, ReadRows(arguments, columns)) { Inputs = ReadInputs(arguments) };
    }

    /// <summary>
    /// Finds the arguments which hold anything of a table. An empty list says as little as null.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <returns>The names of these arguments.</returns>
    public static IEnumerable<string> FindFilled(JsonElement arguments) => ((string[])[COLUMNS_ARGUMENT, ROWS_ARGUMENT, INPUTS_ARGUMENT]).Where(name =>
        arguments.TryGetProperty(name, out var value) && value.ValueKind is not JsonValueKind.Null && !(value.ValueKind is JsonValueKind.Array && value.GetArrayLength() == 0));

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

            columns.Add(new(name, type, ReadFormat(item, type, $"column {columns.Count + 1}")));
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
            FORMULA => TableColumnType.FORMULA,
            _ => null,
        };

        type = knownType ?? TableColumnType.TEXT;
        return knownType is not null;
    }

    /// <summary>
    /// Reads how a spreadsheet shall show the numbers of a column, or an input value.
    /// </summary>
    /// <remarks>
    /// The schema demands the property, since not every provider takes an optional one within an object, see
    /// ToolParameterSchemaBuilder. A model which leaves it out all the same says as much as with an empty text, though.
    /// </remarks>
    /// <param name="item">The column or the input value, as the model passed it.</param>
    /// <param name="type">Its type.</param>
    /// <param name="owner">What a refusal calls it.</param>
    /// <returns>The format; null when the model named none.</returns>
    /// <exception cref="ArgumentException">There is no such format, or there are no numbers.</exception>
    private static TableNumberFormat? ReadFormat(JsonElement item, TableColumnType type, string owner)
    {
        if (!item.TryGetProperty(FORMAT_PROPERTY, out var value) || value.ValueKind is JsonValueKind.Null)
            return null;

        if (ToolArgumentReader.TryGetText(value, out var text) && string.IsNullOrWhiteSpace(text))
            return null;

        if (type is not (TableColumnType.NUMBER or TableColumnType.FORMULA))
            throw new ArgumentException($"Only numbers have a '{FORMAT_PROPERTY}', but the one of {owner} was {ToolArgumentReader.Echo(value)}, although its type is neither {NUMBER} nor {FORMULA}. An empty string stands for no format.");

        return text is not null && TableNumberFormat.TryRead(text, out var format) ? format : throw new ArgumentException($"The '{FORMAT_PROPERTY}' of {owner} cannot be {ToolArgumentReader.Echo(value)}. {FORMAT_RULE}");
    }

    private static List<TableInput> ReadInputs(JsonElement arguments)
    {
        var items = ToolArgumentReader.ReadOptionalObjects(arguments, INPUTS_ARGUMENT, INPUT_EXPECTATION, WITHOUT_INPUTS);
        var inputs = new List<TableInput>(items.Count);
        foreach (var item in items)
        {
            if (!item.TryGetProperty(NAME_PROPERTY, out var nameValue) || !ToolArgumentReader.TryGetText(nameValue, out var name) || string.IsNullOrWhiteSpace(name)
                || !item.TryGetProperty(TYPE_PROPERTY, out var typeValue) || !ToolArgumentReader.TryGetText(typeValue, out var typeText) || !TryReadType(typeText, out var type) || type is TableColumnType.FORMULA
                || !item.TryGetProperty(VALUE_PROPERTY, out var value))
                throw new ArgumentException($"Every value of argument '{INPUTS_ARGUMENT}' must be {INPUT_EXPECTATION}, but value {inputs.Count + 1} was {ToolArgumentReader.Echo(item)}.");

            if (!TryReadCell(type, value, out var text, out var cell, out var issue) || cell.Length == 0 || TableCells.IsFormula(type, cell))
                throw TableCellReport.RefuseInput(name, text, issue);

            inputs.Add(new(name.Trim(), type, cell, ReadFormat(item, type, $"the input value '{TableCellReport.Echo(name)}'")));
        }

        return inputs;
    }

    /// <summary>
    /// Reads the rows, and checks every cell against the type of its column.
    /// </summary>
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
                if (!TryReadCell(columns[columnIndex].Type, rows[rowIndex][columnIndex], out var text, out cells[columnIndex], out var issue))
                    report.Add(rowIndex + 1, columnIndex, text, issue);
            }

            checkedRows.Add(cells);
        }

        report.ThrowIfAny();
        return checkedRows;
    }

    /// <summary>
    /// Reads a single value, which has to fit a type.
    /// </summary>
    /// <remarks>
    /// Many models write a number, true, or false without quotes, whatever the schema says. For that type, it says the same
    /// as the string, so its JSON counts as the text of the cell: that keeps every digit, which a double would not. For a
    /// text, it is refused, since 007 has lost its zeros before it gets here. The JSON of anything else, such as null or a
    /// list, fits no type.
    /// </remarks>
    private static bool TryReadCell(TableColumnType type, JsonElement value, out string text, out string cell, out TableCellIssue issue)
    {
        if (ToolArgumentReader.TryGetText(value, out var writtenText))
        {
            text = writtenText;
            return TableCells.TryRead(type, text, out cell, out issue);
        }

        text = value.GetRawText();
        if (type is not TableColumnType.TEXT)
            return TableCells.TryRead(type, text, out cell, out issue);

        cell = string.Empty;
        issue = TableCellIssue.NOT_A_TEXT;
        return false;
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