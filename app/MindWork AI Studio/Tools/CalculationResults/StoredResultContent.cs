using AIStudio.Tools.Mathematics.NumericalMatrices;
using AIStudio.Tools.Tables;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// What an export has to know about a stored result before it writes the first row of it.
/// </summary>
/// <param name="Store">The results of its chat.</param>
/// <param name="Result">The reference of the result.</param>
/// <param name="Header">What its file says about it.</param>
/// <param name="HasBothForms">Whether there are decimals as well as exact values.</param>
/// <param name="HasComplexNumbers">Whether any of its numbers has an imaginary part.</param>
internal sealed record StoredResultContent(CalculationResultStore Store, StoredCalculationResult Result, CalculationResultHeader Header, bool HasBothForms, bool HasComplexNumbers)
{
    /// <summary>
    /// How many columns the decimals take in a file: two for each column of complex numbers, see StoredResultRows.
    /// </summary>
    public long DecimalColumnCount => this.Header.ColumnCount * (this.HasComplexNumbers ? 2L : 1L);

    /// <summary>
    /// Whether an Excel file has room for all rows and columns.
    /// </summary>
    public bool FitsIntoWorkbook => WorkbookCells.HasRoomFor(this.Header.RowCount, this.DecimalColumnCount);

    /// <summary>
    /// Looks through a result, up to its first complex number.
    /// </summary>
    /// <param name="store">The results of its chat.</param>
    /// <param name="result">The reference of the result.</param>
    /// <param name="token">The cancellation token.</param>
    /// <exception cref="CalculationResultException">The file is missing, or it does not hold what AI Studio wrote.</exception>
    public static async Task<StoredResultContent> InspectAsync(CalculationResultStore store, StoredCalculationResult result, CancellationToken token)
    {
        await using var reader = await store.OpenAsync(result, token);
        var hasBothForms = false;
        var hasComplexNumbers = false;

        // The numbers of a table are real ones, and it has only one form of them:
        if (reader.Header.Kind is not CalculationResultKind.TABLE)
        {
            await foreach (var row in reader.ReadRowsAsync(token))
            {
                hasBothForms |= row is { Exact: not null, Decimals: not null };
                hasComplexNumbers = Enumerable.Range(0, reader.Header.ColumnCount).Any(index => row.DecimalOrExactAt(index) is { } value && value.EndsWith('i') && TrySplit(value, out _, out _));
                if (hasComplexNumbers)
                    break;
            }
        }

        return new(store, result, reader.Header, hasBothForms, hasComplexNumbers);
    }

    /// <summary>
    /// Takes a number apart into its real and its imaginary part.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <param name="real">The real part, in the form of TableCells.</param>
    /// <param name="imaginary">The imaginary part, in the same form; 0 for a real number.</param>
    /// <returns>Whether both of them are numbers. This is not so for an exact value such as sqrt(2)*i.</returns>
    public static bool TrySplit(string value, out string real, out string imaginary)
    {
        NumericalDecimals.Split(value, out real, out imaginary);
        return TryReadNumber(real, out real) && TryReadNumber(imaginary, out imaginary);
    }

    /// <summary>
    /// Brings a number into the form of TableCells, which takes a formula for one as well.
    /// </summary>
    private static bool TryReadNumber(string text, out string number) => TableCells.TryRead(TableColumnType.NUMBER, text, out number, out _) && number.Length > 0 && !TableCells.IsFormula(TableColumnType.NUMBER, number);
}