using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;
using AngouriMath.Core;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Computes what follows from the rank of a matrix: its echelon form and its null space.
/// </summary>
/// <remarks>
/// All of it depends on which entries become pivots, so with variables, every result holds only where the last pivot is not 0. The
/// tool gives this single condition instead of a result for each case, since the cases double with every pivot.<br/><br/>
/// The check has two halves. The columns without a pivot have to be sums of those with one, so the rank is not larger; and the pivot
/// rows and columns need a determinant other than 0, so it is not smaller. Neither of them uses anything of the elimination but
/// where the pivots are.<br/><br/>
/// The rules of MatrixAlgebra hold here as well: the caller makes sure that all rows are equally long, entries may be complex, and
/// there is one for each call of a tool, inside a computation of MathComputationService.
/// </remarks>
/// <param name="domain">Whether the variables stand for real or for complex numbers. Complex ones are needed as soon as an entry is not real.</param>
/// <param name="doubtfulValues">Counts the values of the call which take many digits.</param>
/// <param name="issues">The issues of the result.</param>
/// <param name="logger">Hears about proofs which contradict the values of the expressions.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class LinearSystemAlgebra(Domain domain, DoubtfulValues doubtfulValues, List<string> issues, ILogger logger, CancellationToken token)
{
    private static readonly Entity ZERO = Entity.Number.Integer.Zero;

    private readonly MatrixWorkspace workspace = new(domain, doubtfulValues, issues, logger, token);

    /// <summary>
    /// Finds how many rows or columns of a matrix are independent.
    /// </summary>
    /// <param name="rows">The rows of the matrix.</param>
    /// <returns>The rank, a number.</returns>
    /// <exception cref="MathComputationException">The matrix is too large, or nothing decides whether a pivot is 0.</exception>
    public LinearAlgebraResult Rank(IReadOnlyList<IReadOnlyList<Entity>> rows)
    {
        var matrix = this.workspace.Read(rows);
        var reduced = this.workspace.Elimination.FindRank(matrix.Exact);
        var rank = this.workspace.Writer.Write(ExactMatrix.Of(1, 1, (_, _) => ExactFraction.Of(reduced.Rank)));
        return this.workspace.ResultOf(rank, LinearAlgebraShape.NUMBER, this.workspace.Writer.Simplify(reduced.Denominator), "the rank can be smaller", () =>
        {
            var isNotSmaller = this.IsRankNotSmaller(matrix, reduced);

            // No matrix has more independent rows than rows, nor more independent columns than columns:
            if (reduced.Rank == Math.Min(matrix.RowCount, matrix.ColumnCount))
                return isNotSmaller;

            // With the pivot columns in front, the echelon form says how the others follow from them:
            var others = ColumnsWithoutPivot(matrix, reduced);
            var ordered = matrix.Part(AllRows(matrix), [..reduced.PivotColumns, ..others]);
            var echelon = this.workspace.Elimination.Reduce(ordered.Exact, reduced.Rank);
            var coefficients = this.workspace.Elimination.Divide(echelon, this.workspace.Writer.Simplify(echelon.Denominator), reduced.Rank)
                .Part([..Enumerable.Range(0, reduced.Rank)], [..Enumerable.Range(reduced.Rank, others.Length)]);
            return SymbolicResultCheck.Combined(isNotSmaller, this.workspace.Check.SpansTheOthers(matrix, reduced.PivotColumns, others, this.workspace.Writer.Write(coefficients)));
        });
    }

    /// <summary>
    /// Brings a matrix into its reduced row echelon form.
    /// </summary>
    /// <param name="rows">The rows of the matrix.</param>
    /// <returns>The echelon form, a matrix, and its pivot columns.</returns>
    /// <exception cref="MathComputationException">The matrix or the result is too large, or nothing decides whether a pivot is 0.</exception>
    public LinearAlgebraResult EchelonForm(IReadOnlyList<IReadOnlyList<Entity>> rows)
    {
        var matrix = this.workspace.Read(rows);
        var reduced = this.workspace.Elimination.Reduce(matrix.Exact, matrix.ColumnCount);
        var pivot = this.workspace.Writer.Simplify(reduced.Denominator);
        var echelon = this.workspace.Writer.Write(this.workspace.Elimination.Divide(reduced, pivot, matrix.ColumnCount));
        var result = this.workspace.ResultOf(echelon, LinearAlgebraShape.MATRIX, pivot, "the echelon form can be another one", () =>
        {
            var others = ColumnsWithoutPivot(matrix, reduced);
            var coefficients = echelon.Part([..Enumerable.Range(0, reduced.Rank)], others);
            return SymbolicResultCheck.Combined(this.IsRankNotSmaller(matrix, reduced), this.workspace.Check.SpansTheOthers(matrix, reduced.PivotColumns, others, coefficients));
        });

        return result with { PivotColumns = [..reduced.PivotColumns.Select(column => column + 1)] };
    }

    /// <summary>
    /// Finds all vectors which a matrix turns into zeros.
    /// </summary>
    /// <param name="rows">The rows of the matrix.</param>
    /// <returns>A matrix whose columns span these vectors, and their number. Without any but the zero vector, there is no value.</returns>
    /// <exception cref="MathComputationException">The matrix or the result is too large, or nothing decides whether a pivot is 0.</exception>
    public LinearAlgebraResult NullSpace(IReadOnlyList<IReadOnlyList<Entity>> rows)
    {
        var matrix = this.workspace.Read(rows);
        var reduced = this.workspace.Elimination.Reduce(matrix.Exact, matrix.ColumnCount);
        var pivot = this.workspace.Writer.Simplify(reduced.Denominator);
        var others = ColumnsWithoutPivot(matrix, reduced);
        var basis = this.workspace.Writer.Write(this.BasisOf(this.workspace.Elimination.Divide(reduced, pivot, matrix.ColumnCount), reduced.PivotColumns, others));
        var result = this.workspace.ResultOf(basis, others.Length == 0 ? LinearAlgebraShape.NONE : LinearAlgebraShape.MATRIX, pivot, "the null space can be larger", () =>
            SymbolicResultCheck.Combined(this.IsRankNotSmaller(matrix, reduced), this.workspace.Check.HasProduct(matrix, basis, "The result", (_, _) => ZERO)));

        return result with { Dimension = others.Length };
    }

    /// <summary>
    /// The vectors which span the null space, one for each column without a pivot: 1 there, 0 in the others, and in the pivot columns what makes up for it.
    /// </summary>
    private ExactMatrix BasisOf(ExactMatrix echelon, IReadOnlyList<int> pivotColumns, int[] others)
    {
        var steps = pivotColumns.Select(KeyValuePair.Create).ToDictionary();
        return ExactMatrix.Of(echelon.ColumnCount, others.Length, (row, column) =>
        {
            if (steps.TryGetValue(row, out var step))
                return this.workspace.Arithmetic.Fractions.Subtract(ExactFraction.ZERO, echelon[step, others[column]]);

            return row == others[column] ? ExactFraction.ONE : ExactFraction.ZERO;
        });
    }

    private SymbolicVerification IsRankNotSmaller(MatrixOperand matrix, ReducedMatrix reduced) => this.workspace.Determinants.IsOtherThanZero(matrix.Part(reduced.PivotRows, reduced.PivotColumns));

    private static int[] ColumnsWithoutPivot(MatrixOperand matrix, ReducedMatrix reduced) => [..Enumerable.Range(0, matrix.ColumnCount).Except(reduced.PivotColumns)];

    private static int[] AllRows(MatrixOperand matrix) => [..Enumerable.Range(0, matrix.RowCount)];
}