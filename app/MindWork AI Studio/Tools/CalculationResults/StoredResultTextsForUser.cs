using System.Globalization;

using AIStudio.Chat;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.NumericalMatrices;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Tables;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// Words what stands in a stored result for the user, in the language of the user.
/// </summary>
/// <remarks>
/// The file has the form which a model reads: English names, and a point before the decimals. It may come from a chat which
/// somebody imported, so a value which has not this form is shown as it is.
/// </remarks>
internal static class StoredResultTextsForUser
{
    /// <summary>
    /// Stands for a value which is missing.
    /// </summary>
    private const string MISSING_VALUE = "–";

    /// <summary>
    /// How long a value may be to be shown completely. An exact value can have thousands of characters.
    /// </summary>
    private const int MAX_SHOWN_CHARACTERS = 60;

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(StoredResultTextsForUser).Namespace, nameof(StoredResultTextsForUser));

    /// <summary>
    /// Says how accurate the result is, where it holds, how far it was checked, and which rows are missing.
    /// </summary>
    /// <param name="header">What the file says about the result.</param>
    /// <param name="row">Any row of the result, which tells whether there are exact values.</param>
    /// <returns>The sentences, one after the other.</returns>
    public static string Describe(CalculationResultHeader header, CalculationResultRow row)
    {
        List<string> sentences = [];
        if (header.FullRowCount is { } fullRowCount)
            sentences.Add(string.Format(TB("The table had {0} rows, and the first {1} of them were stored."), Count(fullRowCount), Count(header.RowCount)));

        if (DescribeAccuracy(header, row) is { } accuracy)
            sentences.Add(accuracy);

        if (header.Condition is { Length: > 0 } condition)
            sentences.Add(string.Format(TB("The result holds under this condition: {0}."), condition));

        sentences.Add(header.Verification switch
        {
            SymbolicVerification.PROVED => TB("The result is proved."),
            SymbolicVerification.PASSED => TB("The result passed a numerical check."),
            SymbolicVerification.FAILED => TB("The result failed its check, so it is wrong."),
            _ => TB("The result could not be checked."),
        });

        return string.Join(' ', sentences);
    }

    /// <summary>
    /// Words a value of a vector or a matrix.
    /// </summary>
    /// <param name="value">The decimal or the exact value; null when it is missing.</param>
    /// <param name="culture">How the language of the user writes numbers.</param>
    public static string OfValue(string? value, CultureInfo culture) => value switch
    {
        null => MISSING_VALUE,

        // A complex number has two of them. The syntax of an exact value such as sqrt(2)/3 is the same in every language:
        _ when NumericalDecimals.TryRead(value, out _, out _) => WithDecimalMark(value, culture),
        _ => value.Shorten(MAX_SHOWN_CHARACTERS),
    };

    /// <summary>
    /// Words a cell of a table.
    /// </summary>
    /// <param name="type">What its column holds.</param>
    /// <param name="format">How its column shows numbers; null for all of their digits.</param>
    /// <param name="cell">The cell, in the form of TableCells; null when it is missing.</param>
    /// <param name="culture">How the language of the user writes numbers and dates.</param>
    public static string OfCell(TableColumnType type, TableNumberFormat? format, string? cell, CultureInfo culture) => (type, cell) switch
    {
        (_, null) => MISSING_VALUE,
        (TableColumnType.NUMBER, _) when format?.Show(cell, culture) is { } number => number,
        (TableColumnType.NUMBER, _) => OfValue(cell, culture),
        (TableColumnType.DATE, _) when DateOnly.TryParseExact(cell, TableCells.DATE_FORMAT, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) => date.ToString("d", culture),
        (TableColumnType.BOOLEAN, TableCells.TRUE_TEXT) => TB("Yes"),
        (TableColumnType.BOOLEAN, TableCells.FALSE_TEXT) => TB("No"),
        _ => cell.Shorten(MAX_SHOWN_CHARACTERS),
    };

    /// <summary>
    /// Words the name of a column.
    /// </summary>
    /// <param name="name">The name, which may have any length.</param>
    public static string OfColumnName(string name) => name.Shorten(MAX_SHOWN_CHARACTERS);

    /// <summary>
    /// Words the number of a row or a column, or how many there are.
    /// </summary>
    /// <param name="count">The number.</param>
    public static string Count(int count) => count.ToString("N0", I18N.I.Culture);

    /// <summary>
    /// Says how accurate the values are; null for a table, whose file does not know it.
    /// </summary>
    private static string? DescribeAccuracy(CalculationResultHeader header, CalculationResultRow row) => header switch
    {
        { Kind: CalculationResultKind.TABLE } => null,
        { Digits: { } digits } when row is { Exact: not null, Decimals: not null } => string.Format(TB("The values are exact, and their decimal numbers have {0} significant digits."), digits.ToString(I18N.I.Culture)),
        _ when row.Exact is not null => TB("The values are exact."),
        { Error: { } error } => string.Format(TB("The values were computed numerically. Each of them is off by at most {0}."), WithDecimalMark(NumericalDecimals.FormatError(error), I18N.I.Culture)),
        { Digits: { } digits } => string.Format(TB("The values were computed numerically, with {0} significant digits."), digits.ToString(I18N.I.Culture)),
        _ => TB("The values were computed numerically. How accurate they are is not known."),
    };

    private static string WithDecimalMark(string number, CultureInfo culture) => number.Replace(".", culture.NumberFormat.NumberDecimalSeparator);
}