using System.Globalization;
using System.Text.RegularExpressions;

using AIStudio.Tools.OpenXml;

namespace AIStudio.Tools.Tables;

/// <summary>
/// Checks the cells of a table which somebody else wrote, such as a model, and brings them into one form.
/// </summary>
/// <remarks>
/// A cell stays a text all the way into the file, since a number as a double would lose digits. In this form, a number has
/// a point before its decimals, a date looks like 2026-12-25, and a boolean is TRUE_TEXT or FALSE_TEXT. An empty text
/// stands for an empty cell in a column of any type, and a formula is as it was written, see IsFormula.
/// </remarks>
internal static partial class TableCells
{
    /// <summary>
    /// How a date is written.
    /// </summary>
    public const string DATE_FORMAT = "yyyy-MM-dd";

    /// <summary>
    /// How the boolean true is written.
    /// </summary>
    public const string TRUE_TEXT = "true";

    /// <summary>
    /// How the boolean false is written.
    /// </summary>
    public const string FALSE_TEXT = "false";

    /// <summary>
    /// Whether a cell is a formula.
    /// </summary>
    /// <remarks>
    /// Neither a number, nor a date, nor a boolean begins with an equals sign. A text may, and stays a text all the same,
    /// e.g., in a table which explains formulas.
    /// </remarks>
    /// <param name="type">The type of its column.</param>
    /// <param name="cell">The cell.</param>
    public static bool IsFormula(TableColumnType type, string cell) => type is not TableColumnType.TEXT && cell.StartsWith('=');

    /// <summary>
    /// Writes the line breaks within a cell the way a spreadsheet does, as a single LF.
    /// </summary>
    /// <param name="text">The text of the cell.</param>
    public static string WithLineBreaksOfSpreadsheets(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

    /// <summary>
    /// Checks that a text fits the type of its column.
    /// </summary>
    /// <remarks>
    /// A text which looks almost like a number or a date is not reinterpreted: 1,500 is a different number in English than
    /// in German, and 03/04/2026 a different day in the United States than in the United Kingdom.<br/><br/>
    ///
    /// Of a formula, only the characters are checked here: whether it can be computed shows with the rest of the table.
    /// </remarks>
    /// <param name="type">The type of the column.</param>
    /// <param name="text">The text.</param>
    /// <param name="cell">The cell in the form described above; empty when the text does not fit.</param>
    /// <param name="issue">Why the text does not fit; NONE when it does.</param>
    /// <returns>Whether the text fits.</returns>
    public static bool TryRead(TableColumnType type, string text, out string cell, out TableCellIssue issue)
    {
        var value = type is TableColumnType.TEXT ? text : text.Trim();
        cell = value;
        issue = TableCellIssue.NONE;
        if (value.Length == 0)
            return true;

        // A formula has to hold nothing but text, whatever its result will be:
        var expectedType = IsFormula(type, value) ? TableColumnType.TEXT : type;
        switch (expectedType)
        {
            case TableColumnType.TEXT when HoldsOnlyText(value):
            case TableColumnType.DATE when DateOnly.TryParseExact(value, DATE_FORMAT, CultureInfo.InvariantCulture, DateTimeStyles.None, out _):
                return true;

            case TableColumnType.NUMBER when Number().IsMatch(value):
                cell = value.TrimStart('+');
                return true;

            case TableColumnType.BOOLEAN when value.Equals(TRUE_TEXT, StringComparison.OrdinalIgnoreCase):
                cell = TRUE_TEXT;
                return true;

            case TableColumnType.BOOLEAN when value.Equals(FALSE_TEXT, StringComparison.OrdinalIgnoreCase):
                cell = FALSE_TEXT;
                return true;
        }

        cell = string.Empty;
        issue = expectedType switch
        {
            TableColumnType.NUMBER => TableCellIssue.NOT_A_NUMBER,
            TableColumnType.DATE => TableCellIssue.NOT_A_DATE,
            TableColumnType.BOOLEAN => TableCellIssue.NOT_A_BOOLEAN,
            TableColumnType.FORMULA => TableCellIssue.NOT_A_FORMULA,
            _ => TableCellIssue.CONTROL_CHARACTER,
        };
        return false;
    }

    /// <summary>
    /// Whether a text holds nothing but characters which can stand in every kind of file.
    /// </summary>
    /// <remarks>
    /// Of the control characters below the space, only the tab and the line breaks can. XML knows no way to write the
    /// others, and so neither does an Excel file.
    /// </remarks>
    public static bool HoldsOnlyText(string text) => OpenXmlText.XmlSafe(text).Length == text.Length;

    // Leading zeros are none of a number: 007 and 01234 are an ID and a postal code, which would lose them.
    [GeneratedRegex(@"^[+-]?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Number();
}