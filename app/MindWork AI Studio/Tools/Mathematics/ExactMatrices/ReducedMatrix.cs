namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// What an elimination made of a matrix: its reduced row echelon form, whose entries all share one denominator.
/// </summary>
/// <param name="Numerators">The rows, multiplied by the denominator. In those below the rank, every column which took part in the search for pivots has the value 0.</param>
/// <param name="Denominator">The last pivot, other than 0: a minor of the matrix, whose rows were multiplied by RowFactors before.</param>
/// <param name="PivotColumns">The column of each pivot, counted from 0; the first pivot is in the first row, and so on.</param>
/// <param name="PivotRows">The row of the original matrix which each pivot comes from, counted from 0.</param>
/// <param name="RowFactors">What each row of the matrix, in its original order, was multiplied by to get rid of its denominators.</param>
/// <param name="HasOddSwaps">Whether an odd number of rows was swapped, which changes the sign of a determinant.</param>
public sealed record ReducedMatrix(IReadOnlyList<IReadOnlyList<ExactPolynomial>> Numerators, ExactPolynomial Denominator, IReadOnlyList<int> PivotColumns, IReadOnlyList<int> PivotRows, IReadOnlyList<ExactPolynomial> RowFactors, bool HasOddSwaps)
{
    /// <summary>
    /// The number of pivots, i.e., the rank of the columns which took part in the search for them.
    /// </summary>
    public int Rank => this.PivotColumns.Count;
}