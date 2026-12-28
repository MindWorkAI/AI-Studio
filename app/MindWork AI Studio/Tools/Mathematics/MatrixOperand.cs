using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// A matrix in both of its forms: the expressions which somebody reads, and the fractions which the tools compute with.
/// </summary>
/// <remarks>
/// The checks use the expressions, so that a mistake on the way from one form to the other does not go unnoticed.
/// </remarks>
/// <param name="entries">The expressions, row by row.</param>
/// <param name="exact">The fractions.</param>
public sealed class MatrixOperand(IReadOnlyList<Entity> entries, ExactMatrix exact)
{
    /// <summary>
    /// The expressions, row by row.
    /// </summary>
    public IReadOnlyList<Entity> Entries => entries;

    /// <summary>
    /// The fractions.
    /// </summary>
    public ExactMatrix Exact => exact;

    /// <summary>
    /// The number of rows.
    /// </summary>
    public int RowCount => exact.RowCount;

    /// <summary>
    /// The number of columns.
    /// </summary>
    public int ColumnCount => exact.ColumnCount;

    /// <summary>
    /// The expression of an entry.
    /// </summary>
    /// <param name="row">Its row, counted from 0.</param>
    /// <param name="column">Its column, counted from 0.</param>
    public Entity this[int row, int column] => entries[row * exact.ColumnCount + column];

    /// <summary>
    /// Picks some rows and columns.
    /// </summary>
    /// <param name="rows">The rows, counted from 0, in the order they are to have.</param>
    /// <param name="columns">The columns, counted from 0, in the order they are to have.</param>
    /// <returns>The smaller matrix.</returns>
    public MatrixOperand Part(IReadOnlyList<int> rows, IReadOnlyList<int> columns) => new([..rows.SelectMany(row => columns.Select(column => this[row, column]))], exact.Part(rows, columns));
}