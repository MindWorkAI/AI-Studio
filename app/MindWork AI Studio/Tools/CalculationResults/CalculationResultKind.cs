namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// What a stored calculation result is.
/// </summary>
public enum CalculationResultKind
{
    /// <summary>
    /// The file does not say so. No result which AI Studio stores is of this kind.
    /// </summary>
    NONE,

    /// <summary>
    /// A vector: one row for each of its entries, with a single column.
    /// </summary>
    VECTOR,

    /// <summary>
    /// A matrix: one row for each of its rows.
    /// </summary>
    MATRIX,

    /// <summary>
    /// A table: one row for each of its rows, and columns which have a name and a type.
    /// </summary>
    TABLE,

    /// <summary>
    /// A kind which only a newer version of AI Studio knows. No result which AI Studio stores is of this kind.
    /// </summary>
    UNKNOWN,
}