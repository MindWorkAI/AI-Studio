using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics.NumericalMatrices;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// A matrix a model passed: written out, or as the ID of a stored result.
/// </summary>
/// <param name="Rows">The entries of each row as text. Those of a stored result are missing until the tool read them from the file.</param>
/// <param name="Stored">The stored result the matrix stands for; null for one which the model wrote out.</param>
/// <param name="Origin">What the stored result passes on to everything computed from it; null for a matrix which the model wrote out, and until the file was read.</param>
public sealed record MatrixArgument(IReadOnlyList<IReadOnlyList<string>> Rows, StoredCalculationResult? Stored = null, StoredResultOrigin? Origin = null)
{
    /// <summary>
    /// The entries of a stored result as numbers, once a numerical computation read them from the file; null for everything else.
    /// </summary>
    public NumericalEntries? Numbers { get; init; }

    /// <summary>
    /// How many rows the matrix has, also before those of a stored result were read.
    /// </summary>
    public int RowCount => this.Stored?.RowCount ?? this.Rows.Count;

    /// <summary>
    /// How many columns the matrix has, also before the rows of a stored result were read.
    /// </summary>
    public int ColumnCount => this.Stored?.ColumnCount ?? this.Rows[0].Count;

    /// <summary>
    /// Whether the matrix has as many rows as columns.
    /// </summary>
    public bool IsSquare => this.RowCount == this.ColumnCount;

    /// <summary>
    /// The matrix for the user who confirms the call.
    /// </summary>
    public string Description => this.Stored?.Id ?? $"[{string.Join(", ", this.Rows.Select(row => $"[{string.Join(", ", row)}]"))}]";
}