namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// A matrix of fractions of an ExactRing.
/// </summary>
/// <remarks>
/// It never changes.
/// </remarks>
public sealed class ExactMatrix
{
    private readonly ExactFraction[][] rows;

    private ExactMatrix(ExactFraction[][] rows, int columnCount)
    {
        this.rows = rows;
        this.ColumnCount = columnCount;
    }

    /// <summary>
    /// Creates a matrix entry by entry.
    /// </summary>
    /// <param name="rowCount">The number of rows.</param>
    /// <param name="columnCount">The number of columns.</param>
    /// <param name="entryAt">The entry of a row and a column, both counted from 0.</param>
    /// <returns>The matrix.</returns>
    public static ExactMatrix Of(int rowCount, int columnCount, Func<int, int, ExactFraction> entryAt) => new([..Enumerable.Range(0, rowCount).Select(row => Enumerable.Range(0, columnCount).Select(column => entryAt(row, column)).ToArray())], columnCount);

    /// <summary>
    /// The matrix with 1 on its diagonal and 0 everywhere else.
    /// </summary>
    /// <param name="size">The number of rows and of columns.</param>
    /// <returns>The matrix.</returns>
    public static ExactMatrix Identity(int size) => Of(size, size, (row, column) => row == column ? ExactFraction.ONE : ExactFraction.ZERO);

    /// <summary>
    /// The number of rows.
    /// </summary>
    public int RowCount => this.rows.Length;

    /// <summary>
    /// The number of columns.
    /// </summary>
    public int ColumnCount { get; }

    /// <summary>
    /// An entry.
    /// </summary>
    /// <param name="row">Its row, counted from 0.</param>
    /// <param name="column">Its column, counted from 0.</param>
    public ExactFraction this[int row, int column] => this.rows[row][column];

    /// <summary>
    /// All entries, row by row.
    /// </summary>
    public IEnumerable<ExactFraction> Entries => this.rows.SelectMany(row => row);

    /// <summary>
    /// The entries of a single row.
    /// </summary>
    /// <param name="row">The row, counted from 0.</param>
    /// <returns>The entries, from left to right.</returns>
    public IReadOnlyList<ExactFraction> RowAt(int row) => this.rows[row];

    /// <summary>
    /// Puts another matrix to the right of this one.
    /// </summary>
    /// <param name="right">The other matrix, with as many rows.</param>
    /// <returns>The wider matrix.</returns>
    public ExactMatrix With(ExactMatrix right) => Of(this.RowCount, this.ColumnCount + right.ColumnCount, (row, column) => column < this.ColumnCount ? this[row, column] : right[row, column - this.ColumnCount]);

    /// <summary>
    /// Picks some rows and columns.
    /// </summary>
    /// <param name="pickedRows">The rows, counted from 0, in the order they are to have.</param>
    /// <param name="pickedColumns">The columns, counted from 0, in the order they are to have.</param>
    /// <returns>The smaller matrix.</returns>
    public ExactMatrix Part(IReadOnlyList<int> pickedRows, IReadOnlyList<int> pickedColumns) => Of(pickedRows.Count, pickedColumns.Count, (row, column) => this[pickedRows[row], pickedColumns[column]]);

    /// <summary>
    /// Turns the rows into columns.
    /// </summary>
    /// <returns>The transposed matrix.</returns>
    public ExactMatrix Transposed() => Of(this.ColumnCount, this.RowCount, (row, column) => this[column, row]);
}