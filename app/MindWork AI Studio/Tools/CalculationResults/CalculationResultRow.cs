namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// One row of a calculation result, which takes one line of its file.
/// </summary>
/// <remarks>
/// A row has exact texts, decimals, or both, with one entry for each column. Null as an entry stands for a missing value.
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
}