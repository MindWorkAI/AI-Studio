namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Finds the blocks of a matrix which decide about its eigenvalues, each of them on its own.
/// </summary>
/// <remarks>
/// With its rows and columns in another order, the same for both, many a matrix has blocks on its diagonal and nothing but zeros
/// below them. The eigenvalues are then those of the blocks. So the eigenvalues of a triangular matrix are the entries on its
/// diagonal, whatever they look like, and the polynomials of all others get shorter.
/// </remarks>
public static class BlockStructure
{
    /// <summary>
    /// Finds the blocks of a matrix, which are as small as its zeros allow.
    /// </summary>
    /// <param name="matrix">The matrix, with as many rows as columns.</param>
    /// <returns>The rows of each block, counted from 0, which are its columns as well. Every entry in a row of one block and a column of an earlier one is 0.</returns>
    public static IReadOnlyList<int[]> BlocksOf(ExactMatrix matrix)
    {
        // Each entry other than 0 leads from its row to its column. A block is what leads back to where it started:
        var size = matrix.RowCount;
        var isReachable = new bool[size, size];
        for (var row = 0; row < size; row++)
            for (var column = 0; column < size; column++)
                isReachable[row, column] = row == column || !matrix[row, column].IsZero;

        for (var middle = 0; middle < size; middle++)
            for (var start = 0; start < size; start++)
                for (var end = 0; end < size; end++)
                    isReachable[start, end] |= isReachable[start, middle] && isReachable[middle, end];

        // Whoever reaches another block, but is not reached from there, reaches more than that one does:
        return
        [
            ..Enumerable.Range(0, size)
                .Where(row => Enumerable.Range(0, row).All(earlier => !IsSameBlock(row, earlier)))
                .OrderByDescending(row => Enumerable.Range(0, size).Count(end => isReachable[row, end]))
                .ThenBy(row => row)
                .Select(row => Enumerable.Range(0, size).Where(other => IsSameBlock(row, other)).ToArray())
        ];

        bool IsSameBlock(int row, int other) => isReachable[row, other] && isReachable[other, row];
    }

    /// <summary>
    /// Finds the rows which take part when a matrix is multiplied by a vector of one of its blocks, again and again.
    /// </summary>
    /// <param name="matrix">The matrix, with as many rows as columns.</param>
    /// <param name="block">The rows of the block, counted from 0.</param>
    /// <returns>The rows in their order. Next to those of the block, there are all rows of some earlier blocks. In every other row, such a product is 0.</returns>
    public static int[] RowsReachedFrom(ExactMatrix matrix, IReadOnlyList<int> block)
    {
        var reached = new SortedSet<int>(block);
        var open = new Queue<int>(block);
        while (open.TryDequeue(out var column))
            for (var row = 0; row < matrix.RowCount; row++)
                if (!matrix[row, column].IsZero && reached.Add(row))
                    open.Enqueue(row);

        return [..reached];
    }
}