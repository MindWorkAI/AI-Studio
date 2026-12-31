namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// One row of a calculation result, which takes one line of its file.
/// </summary>
/// <remarks>
/// A row of a table has cells, and a row of any other result has exact texts, decimals, or both, always with one entry for
/// each column. Null as an entry stands for a missing value.
/// </remarks>
public sealed record CalculationResultRow
{
    /// <summary>
    /// The exact values in the syntax of the Mathematics tools, such as sqrt(2) or 1/3; null for a result which was only computed numerically.
    /// </summary>
    public List<string?>? Exact { get; set; }

    /// <summary>
    /// The values as decimals, e.g., 1.4142; null for a result with variables. A complex value holds both of its parts.
    /// </summary>
    public List<string?>? Decimals { get; set; }

    /// <summary>
    /// The cells of a table, each in the form TableCells gives a cell of its type, e.g., 1.5, 2026-12-25, or true; null for any other result.
    /// </summary>
    public List<string?>? Cells { get; set; }

    /// <summary>
    /// The decimal of a column, or in its place the exact value, such as one with a variable; null when the value is missing, and for a row of a table.
    /// </summary>
    /// <param name="index">The index of the column, counted from 0.</param>
    internal string? DecimalOrExactAt(int index) => this.Decimals?[index] ?? this.Exact?[index];
}