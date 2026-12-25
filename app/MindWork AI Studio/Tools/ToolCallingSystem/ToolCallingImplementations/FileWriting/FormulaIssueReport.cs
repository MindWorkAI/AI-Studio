using AIStudio.Tools.Rust;
using AIStudio.Tools.Tables;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Collects the formulas of a table which cannot be computed, and tells the model about all of them at once.
/// </summary>
/// <remarks>
/// It does so for the same reason as TableCellReport. A formula usually runs through a column with the same mistake, so
/// the cells come together for each of them. They go by their names, such as C7, since the formulas use these as well.
/// </remarks>
/// <param name="table">The table.</param>
internal sealed class FormulaIssueReport(TableData table)
{
    private const int MAX_PROBLEMS = 10;

    private const int MAX_CELLS = 5;

    private readonly OrderedDictionary<string, List<SpreadsheetPosition>> problems = new(StringComparer.Ordinal);
    private bool needsNotation;

    /// <summary>
    /// Adds what the runtime found.
    /// </summary>
    /// <param name="issue">What is wrong.</param>
    public void Add(FormulaIssue issue)
    {
        this.needsNotation |= issue.Code is FormulaIssueCode.SYNTAX_ERROR or FormulaIssueCode.FUNCTION_NOT_AVAILABLE or FormulaIssueCode.UNKNOWN_NAME;
        this.Add(issue.Cell, Describe(issue));
    }

    /// <summary>
    /// Adds a problem.
    /// </summary>
    /// <param name="cell">The cell of the formula; null for the name of an input value and for the table as a whole.</param>
    /// <param name="problem">What is wrong, as a whole sentence.</param>
    public void Add(SpreadsheetPosition? cell, string problem)
    {
        if (!this.problems.TryGetValue(problem, out var cells))
            this.problems.Add(problem, cells = []);

        if (cell is { } position)
            cells.Add(position);
    }

    /// <summary>
    /// Refuses the table when there is a problem.
    /// </summary>
    /// <exception cref="ArgumentException">There is one.</exception>
    public void ThrowIfAny()
    {
        if (this.problems.Count == 0)
            return;

        var lastCell = new SpreadsheetPosition(table.Rows.Count + 1, table.Columns.Count);
        var sentences = this.problems.Take(MAX_PROBLEMS).Select(problem => problem.Value.Count == 0 ? problem.Key : $"{this.NameCells(problem.Value)}: {problem.Key}");
        var others = this.problems.Count > MAX_PROBLEMS ? $" The number of further problems is {this.problems.Count - MAX_PROBLEMS}." : string.Empty;
        var notation = this.needsNotation ? " A formula has the English names of the functions, commas between arguments, and a point before decimals, whatever the language of the user." : string.Empty;
        throw new ArgumentException($"The table reaches from A1 to {lastCell.Name}, where row 1 is the header, and cannot be computed. {string.Join(' ', sentences)}{others}{notation}");
    }

    /// <summary>
    /// Names the first cells with a problem, and repeats the formula of the very first one.
    /// </summary>
    private string NameCells(List<SpreadsheetPosition> cells)
    {
        var first = cells[0];
        var formula = TableCellReport.Echo(table.Rows[first.Row - 2][first.Column - 1]);
        var names = cells.Take(MAX_CELLS).Select((cell, index) => index == 0 ? $"{cell.Name} ('{formula}')" : cell.Name);
        return $"{string.Join(", ", names)}{(cells.Count > MAX_CELLS ? $", and {cells.Count - MAX_CELLS} more" : string.Empty)}";
    }

    /// <summary>
    /// Words what the runtime found.
    /// </summary>
    /// <remarks>
    /// Each sentence states what is the case, and the rest is up to the model. The limits are those of Excel, which the
    /// runtime checks.
    /// </remarks>
    private static string Describe(FormulaIssue issue)
    {
        var subject = TableCellReport.Echo(issue.Subject);
        var relatedCells = string.Join(", ", issue.RelatedCells.Select(cell => cell.Name));
        return issue.Code switch
        {
            FormulaIssueCode.INVALID_INPUT_NAME => $"The name of the input value '{subject}' cannot stand in a formula: a name begins with a letter or an underscore, holds only letters, digits, underscores, and points, and does not look like a cell, such as Q1 or CO2.",
            FormulaIssueCode.DUPLICATE_INPUT_NAME => $"More than one input value has the name '{subject}', in which the case makes no difference.",
            FormulaIssueCode.FORMULA_TOO_LONG => "The formula is longer than 8192 characters.",
            FormulaIssueCode.NESTED_TOO_DEEPLY => "The formula has more than 64 levels of parentheses.",
            FormulaIssueCode.SYNTAX_ERROR when issue.Subject is "(" => "An opening parenthesis lacks its closing one.",
            FormulaIssueCode.SYNTAX_ERROR when issue.Subject is ")" => "A closing parenthesis lacks its opening one.",
            FormulaIssueCode.SYNTAX_ERROR when issue.Character is { } character => $"The formula makes no sense from its character {character} on.",
            FormulaIssueCode.SYNTAX_ERROR => "The formula makes no sense.",
            FormulaIssueCode.NOT_SUPPORTED when subject.Length > 0 => $"The tool does not support this part of the formula: {subject}.",
            FormulaIssueCode.NOT_SUPPORTED => "The tool does not support a part of the formula.",
            FormulaIssueCode.FUNCTION_NOT_AVAILABLE => $"The function {subject} is not available.",
            FormulaIssueCode.WRONG_ARGUMENT_COUNT => $"The function {subject} takes another number of arguments.",
            FormulaIssueCode.ARGUMENT_MISSING => $"An argument of {subject} is empty.",
            FormulaIssueCode.OTHER_SHEET => "The formula reads another sheet or file, but there is nothing except the cells of this table and the input values, which go by their names.",
            FormulaIssueCode.OUTSIDE_TABLE => $"{subject} lies outside of the table.",
            FormulaIssueCode.UNKNOWN_NAME => $"The name '{subject}' belongs neither to a function nor to a value of argument '{TableArguments.INPUTS_ARGUMENT}'.",
            FormulaIssueCode.RANGE_NOT_ALLOWED when issue.Subject is "=" => "The result would be several cells, but a formula fills only its own.",
            FormulaIssueCode.RANGE_NOT_ALLOWED => $"There are several cells where {subject} takes a single value.",
            FormulaIssueCode.RANGE_REQUIRED => $"There is a value where {subject} takes cells.",
            FormulaIssueCode.RANGES_DIFFER => $"The ranges of {subject} differ in their size.",
            FormulaIssueCode.LINE_REQUIRED => $"There is a block of cells where {subject} takes a single row or column.",
            FormulaIssueCode.SEVERAL_CELLS => "The result would be several cells, but a formula fills only its own.",
            FormulaIssueCode.TEXT_TOO_LONG => "A text within the formula is longer than 255 characters.",
            FormulaIssueCode.DEPENDS_ON_LANGUAGE => $"The text '{subject}' stands for a number or a date, which a spreadsheet reads differently in each language. A number needs no quotes, and DATE(2026,12,25) is the same day everywhere.",
            FormulaIssueCode.CIRCULAR_REFERENCE when issue.RelatedCells.Count > 1 => $"The formula depends on its own result through the cells {relatedCells}.",
            FormulaIssueCode.CIRCULAR_REFERENCE => "The formula depends on its own result.",
            FormulaIssueCode.TEXT_GROWS_TOO_LARGE => "The text which the formula puts together could become far too long.",
            FormulaIssueCode.TOO_MUCH_WORK => "All formulas together read so many cells that computing them would take too long.",
            FormulaIssueCode.RESULT_TOO_LONG => $"The result is longer than the {WorkbookCells.MAX_CHARACTERS} characters which a cell holds.",
            FormulaIssueCode.DECIMALS_IN_JOINED_TEXT => $"The formula joins the texts of whole ranges, but {relatedCells} holds a number with decimals, whose text depends on the language of the spreadsheet.",
            FormulaIssueCode.RESULT_IS_ERROR => $"The result is {subject}.",
            _ => "The tool cannot compute the formula.",
        };
    }
}