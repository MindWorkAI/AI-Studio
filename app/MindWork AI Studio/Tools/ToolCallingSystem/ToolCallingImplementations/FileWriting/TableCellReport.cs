using System.Diagnostics;

using AIStudio.Chat;
using AIStudio.Tools.Tables;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Collects the cells of a table which cannot stand in the file, and tells the model about all of them at once.
/// </summary>
/// <remarks>
/// A model writes a whole table for every try. Told only about the first wrong cell, it would write the table once more
/// for each of the others, although one mistake, such as a comma before the decimals, usually runs through a column.
/// </remarks>
/// <param name="columns">The columns of the table.</param>
internal sealed class TableCellReport(IReadOnlyList<TableColumn> columns)
{
    private const int MAX_EXAMPLES = 5;

    private const int MAX_ECHO_CHARACTERS = 40;

    private readonly List<string> examples = [];
    private readonly SortedSet<TableCellIssue> issues = [];
    private int count;

    /// <summary>
    /// Adds a cell which cannot stand in the file.
    /// </summary>
    /// <param name="rowNumber">The number of its row, counted from 1 below the header.</param>
    /// <param name="columnIndex">The index of its column, counted from 0.</param>
    /// <param name="text">The text, as the model wrote it.</param>
    /// <param name="issue">Why it cannot stand there.</param>
    public void Add(int rowNumber, int columnIndex, string text, TableCellIssue issue)
    {
        this.count++;
        this.issues.Add(issue);
        if (this.examples.Count < MAX_EXAMPLES)
            this.examples.Add($"row {rowNumber}, column {NameOf(columns, columnIndex)}: '{Echo(text)}'");
    }

    /// <summary>
    /// Refuses the table when there is such a cell.
    /// </summary>
    /// <exception cref="ArgumentException">There is one.</exception>
    public void ThrowIfAny()
    {
        if (this.count == 0)
            return;

        var others = this.count > this.examples.Count ? $", and {this.count - this.examples.Count} more" : string.Empty;
        throw new ArgumentException($"The table cannot hold these cells, whose rows count from 1 below the header: {string.Join("; ", this.examples)}{others}. {string.Join(' ', this.issues.Select(RuleOf))} An empty text leaves a cell empty.");
    }

    /// <summary>
    /// Refuses a value which formulas are to use by its name, but which is none.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="text">The value, as the model wrote it.</param>
    /// <param name="issue">Why it is none; NONE when a formula or nothing stands in its place.</param>
    public static ArgumentException RefuseInput(string name, string text, TableCellIssue issue) =>
        new($"The input value '{Echo(name)}' cannot be '{Echo(text)}'. {(issue is TableCellIssue.NONE ? "An input value is neither empty nor a formula." : RuleOf(issue))}");

    /// <summary>
    /// Names a column for the model, by its number and by its name where it has one.
    /// </summary>
    /// <param name="columns">The columns of the table.</param>
    /// <param name="columnIndex">The index of the column, counted from 0.</param>
    public static string NameOf(IReadOnlyList<TableColumn> columns, int columnIndex) => columns[columnIndex].Name is { Length: > 0 } name ? $"{columnIndex + 1} ('{Echo(name)}')" : $"{columnIndex + 1}";

    /// <summary>
    /// What a refusal repeats back of a text the model wrote, in a single line.
    /// </summary>
    /// <param name="text">The text.</param>
    public static string Echo(string text) => string.Concat(text.Shorten(MAX_ECHO_CHARACTERS).Select(character => char.IsControl(character) ? ' ' : character));

    /// <summary>
    /// What a cell looks like which avoids an issue.
    /// </summary>
    private static string RuleOf(TableCellIssue issue) => issue switch
    {
        TableCellIssue.NOT_A_NUMBER => "A number has a point before its decimals, no separators between its thousands, no leading zeros, and no unit, e.g., -1234.5; an ID or a postal code belongs in a column of the type text.",
        TableCellIssue.NOT_A_DATE => "A date is a day which exists, written like 2026-12-25; anything else, such as a month or a time, belongs in a column of the type text.",
        TableCellIssue.NOT_A_BOOLEAN => "A boolean is true or false.",
        TableCellIssue.NOT_A_FORMULA => """A column of the type formula holds only formulas, which begin with an equals sign; a text among them is one as well, e.g., ="Total".""",
        TableCellIssue.NOT_A_TEXT => """A column of the type text takes only strings, also for an ID, which could lose its leading zeros without the quotes, e.g., "007".""",
        TableCellIssue.CONTROL_CHARACTER => "Of the control characters, a text may hold only tabs and line breaks.",
        TableCellIssue.TOO_MANY_DIGITS => $"In an Excel file and in a table with formulas, a number keeps at most {WorkbookCells.MAX_DIGITS} digits, not counting the zeros at its beginning and end; an ID with more digits belongs in a column of the type text.",
        TableCellIssue.NUMBER_OUT_OF_RANGE => "In an Excel file and in a table with formulas, a number lies between -9.99999999999999E+307 and 9.99999999999999E+307, and is either 0 or at least 2.2250738585072014E-308 away from it.",
        TableCellIssue.DATE_TOO_EARLY => "Neither an Excel file nor a formula knows reliable dates before 1900-03-01; earlier ones belong in a column of the type text.",
        TableCellIssue.TEXT_TOO_LONG => $"In an Excel file and in a table with formulas, a cell holds at most {WorkbookCells.MAX_CHARACTERS} characters.",
        _ => throw new UnreachableException($"A cell without an issue ({issue}) was reported as one which has one."),
    };
}