using System.Globalization;

namespace AIStudio.Tools.Tables;

/// <summary>
/// What an Excel file can hold, and how it holds it.
/// </summary>
/// <remarks>
/// Excel changes what goes beyond its limits without a word, e.g., it turns the last digits of a long number into zeros,
/// or calls the whole file damaged. So a table is checked against them before it is written. The cells are those which
/// TableCells read.
/// </remarks>
internal static class WorkbookCells
{
    /// <summary>
    /// How many rows a sheet has, the header included.
    /// </summary>
    public const int MAX_ROWS = 1_048_576;

    /// <summary>
    /// How many columns a sheet has.
    /// </summary>
    public const int MAX_COLUMNS = 16_384;

    /// <summary>
    /// How many characters a cell holds.
    /// </summary>
    public const int MAX_CHARACTERS = 32_767;

    /// <summary>
    /// How many digits of a number Excel keeps.
    /// </summary>
    public const int MAX_DIGITS = 15;

    private const double LARGEST_NUMBER = 9.99999999999999E+307;

    private const double SMALLEST_NUMBER = 2.2250738585072014E-308;

    /// <summary>
    /// The first day which every spreadsheet counts alike.
    /// </summary>
    /// <remarks>
    /// Excel knows a 29 February 1900, which never was, so every day before the following one has another number there
    /// than in LibreOffice.
    /// </remarks>
    private static readonly DateOnly FIRST_DATE = new(1900, 3, 1);

    /// <summary>
    /// The last day which a spreadsheet knows.
    /// </summary>
    private static readonly DateOnly LAST_DATE = new(9999, 12, 31);

    /// <summary>
    /// The day from which the days since FIRST_DATE are counted.
    /// </summary>
    private static readonly DateOnly DAY_ZERO = new(1899, 12, 30);

    /// <summary>
    /// Finds out whether a sheet has room for a table.
    /// </summary>
    /// <param name="rowCount">How many rows the table has below its header.</param>
    /// <param name="columnCount">How many columns it has.</param>
    public static bool HasRoomFor(long rowCount, long columnCount) => rowCount < MAX_ROWS && columnCount <= MAX_COLUMNS;

    /// <summary>
    /// Finds out whether a cell can hold the name of a column.
    /// </summary>
    /// <param name="name">The name.</param>
    public static bool HoldsName(string name) => name.Length <= MAX_CHARACTERS;

    /// <summary>
    /// Finds out whether an Excel file can hold a cell as it is.
    /// </summary>
    /// <param name="type">The type of its column.</param>
    /// <param name="cell">The cell.</param>
    /// <returns>Why the file cannot hold it; NONE when it can.</returns>
    public static TableCellIssue Check(TableColumnType type, string cell) => type switch
    {
        _ when cell.Length == 0 => TableCellIssue.NONE,

        // What a formula may be, and what its result, shows once it is computed:
        _ when TableCells.IsFormula(type, cell) => TableCellIssue.NONE,
        TableColumnType.NUMBER => CheckNumber(cell),
        TableColumnType.DATE when DateOf(cell) < FIRST_DATE => TableCellIssue.DATE_TOO_EARLY,
        TableColumnType.TEXT when cell.Length > MAX_CHARACTERS => TableCellIssue.TEXT_TOO_LONG,
        _ => TableCellIssue.NONE,
    };

    /// <summary>
    /// Tells the day behind a number, the opposite of DayNumberOf.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <returns>The date, as TableCells reads it; null when the number stands for no day which every spreadsheet counts alike, or for a time of a day.</returns>
    public static string? FindDate(double number)
    {
        if (!double.IsInteger(number) || number < FIRST_DATE.DayNumber - DAY_ZERO.DayNumber || number > LAST_DATE.DayNumber - DAY_ZERO.DayNumber)
            return null;

        return DAY_ZERO.AddDays((int)number).ToString(TableCells.DATE_FORMAT, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The number by which an Excel file knows a day.
    /// </summary>
    /// <param name="cell">The date, as TableCells read it.</param>
    public static int DayNumberOf(string cell) => DateOf(cell).DayNumber - DAY_ZERO.DayNumber;

    /// <summary>
    /// The text by which an Excel file knows a number which was computed, with all of its digits.
    /// </summary>
    /// <param name="number">The number.</param>
    public static string ExactTextOf(double number) => TextOf(number, "R");

    /// <summary>
    /// The text of a number which was computed, with as many digits as Excel shows: 0.1+0.2 is 0.3 rather than
    /// 0.30000000000000004.
    /// </summary>
    /// <param name="number">The number.</param>
    public static string RoundedTextOf(double number) => TextOf(number, $"G{MAX_DIGITS}");

    // A computed zero may be negative, which no spreadsheet shows:
    private static string TextOf(double number, string format) => number == 0 ? "0" : number.ToString(format, CultureInfo.InvariantCulture);

    /// <summary>
    /// The name of a column, e.g., A, Z, or AA.
    /// </summary>
    /// <param name="index">The index of the column, counted from 0.</param>
    public static string ColumnNameOf(int index)
    {
        const int LETTERS = 26;
        var name = string.Empty;
        for (var rest = index + 1; rest > 0; rest = (rest - 1) / LETTERS)
            name = (char)('A' + (rest - 1) % LETTERS) + name;

        return name;
    }

    private static DateOnly DateOf(string cell) => DateOnly.ParseExact(cell, TableCells.DATE_FORMAT, CultureInfo.InvariantCulture);

    private static TableCellIssue CheckNumber(string cell)
    {
        var exponent = cell.IndexOfAny(['e', 'E']);
        var digits = string.Concat(cell[..(exponent < 0 ? cell.Length : exponent)].Where(char.IsAsciiDigit)).Trim('0');
        switch (digits.Length)
        {
            // The number is 0:
            case 0:
                return TableCellIssue.NONE;

            case > MAX_DIGITS:
                return TableCellIssue.TOO_MANY_DIGITS;
        }

        // One which is far too small reads as 0, one which is far too large as infinity:
        var size = Math.Abs(double.Parse(cell, NumberStyles.Float, CultureInfo.InvariantCulture));
        return size is < SMALLEST_NUMBER or > LARGEST_NUMBER ? TableCellIssue.NUMBER_OUT_OF_RANGE : TableCellIssue.NONE;
    }
}