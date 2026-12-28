using System.Globalization;
using System.Numerics;

namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Eliminates the entries of a matrix below and above its pivots, without any fractions.
/// </summary>
/// <remarks>
/// It follows Bareiss: each step multiplies two rows with each other's leading entries, and divides the difference by the pivot
/// before. That division never leaves a remainder, because every entry in between is a minor of the matrix, i.e., the determinant
/// of some of its rows and columns. So the numbers grow no longer than they have to, and no common factor has to be found.<br/><br/>
/// AngouriMath has all of this as well, but not in a way the tools can use, see AngouriMathMatrixBehaviorTests: its results grow
/// beyond any limit with roots and variables, it takes a tiny pivot for 0, and it names no condition.<br/><br/>
/// An entry which is 0 only by its value, such as sin(1)^2 + cos(1)^2 - 1, never becomes a pivot, but stays as it is. Replacing it
/// by 0 would make the divisions leave a remainder.<br/><br/>
/// Call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="arithmetic">The arithmetic the entries belong to.</param>
public sealed class MatrixElimination(ExactArithmetic arithmetic)
{
    private readonly ExactRing ring = arithmetic.Ring;

    /// <summary>
    /// Brings a matrix into its reduced row echelon form.
    /// </summary>
    /// <param name="matrix">The matrix.</param>
    /// <param name="pivotColumnCount">How many columns, from the left, are searched for pivots. The others, such as the right side of a system, only take part in the steps.</param>
    /// <returns>The reduced matrix.</returns>
    /// <exception cref="MathComputationException">The numbers get too long, the work exceeds the limit, or nothing decides whether a pivot is 0.</exception>
    public ReducedMatrix Reduce(ExactMatrix matrix, int pivotColumnCount) => this.Eliminate(matrix, pivotColumnCount, true, false);

    /// <summary>
    /// Finds the rank of a matrix, with pivots which are numbers wherever possible.
    /// </summary>
    /// <remarks>
    /// The rank may take its pivots from any column, unlike the echelon form: that of [t, 1] is 1 for all values of t, although
    /// the echelon form [1, 1/t] needs t to be other than 0.
    /// </remarks>
    /// <param name="matrix">The matrix.</param>
    /// <returns>The matrix with zeros below its pivots, of which only the rank, the pivots, and the denominator mean something.</returns>
    /// <exception cref="MathComputationException">The numbers get too long, the work exceeds the limit, or nothing decides whether a pivot is 0.</exception>
    public ReducedMatrix FindRank(ExactMatrix matrix) => this.Eliminate(matrix, matrix.ColumnCount, false, true);

    /// <summary>
    /// Computes the determinant of a matrix.
    /// </summary>
    /// <param name="matrix">The matrix, with as many rows as columns.</param>
    /// <returns>The determinant.</returns>
    /// <exception cref="MathComputationException">The numbers get too long, the work exceeds the limit, or nothing decides whether a pivot is 0.</exception>
    public ExactFraction DeterminantOf(ExactMatrix matrix)
    {
        var reduced = this.Eliminate(matrix, matrix.ColumnCount, false, false);
        if (reduced.Rank < matrix.RowCount)
            return ExactFraction.ZERO;

        // One row factor after the other keeps the fraction short:
        var determinant = ExactFraction.Of(reduced.HasOddSwaps ? reduced.Denominator.Negated() : reduced.Denominator);
        return arithmetic.Cancellation.Cancel(reduced.RowFactors.Where(factor => !factor.IsOne).Aggregate(determinant, (value, factor) => arithmetic.Fractions.Divide(value, ExactFraction.Of(factor))));
    }

    /// <summary>
    /// Eliminates column by column.
    /// </summary>
    /// <param name="matrix">The matrix.</param>
    /// <param name="pivotColumnCount">How many columns are searched for pivots.</param>
    /// <param name="isReduced">Whether the entries above the pivots become 0 as well.</param>
    /// <param name="takesAnyColumn">Whether each pivot may come from any column which has none yet.</param>
    private ReducedMatrix Eliminate(ExactMatrix matrix, int pivotColumnCount, bool isReduced, bool takesAnyColumn)
    {
        var rowFactors = new ExactPolynomial[matrix.RowCount];
        var rows = new ExactPolynomial[matrix.RowCount][];
        for (var row = 0; row < matrix.RowCount; row++)
            rows[row] = this.WithoutDenominators(matrix, row, out rowFactors[row]);

        CheckDigits(rows, this.ring);

        var pivotColumns = new List<int>();
        var previousPivot = ExactPolynomial.ONE;
        var hasOddSwaps = false;
        for (var column = 0; column < pivotColumnCount && pivotColumns.Count < rows.Length; column++)
        {
            var step = pivotColumns.Count;
            var searchedColumns = takesAnyColumn ? Enumerable.Range(0, pivotColumnCount).Except(pivotColumns) : [column];
            if (this.FindPivot(rows, step, searchedColumns) is not { } position)
            {
                if (takesAnyColumn)
                    break;

                continue;
            }

            if (position.Row != step)
            {
                (rows[step], rows[position.Row]) = (rows[position.Row], rows[step]);
                hasOddSwaps = !hasOddSwaps;
            }

            var pivot = rows[step][position.Column];
            var divisor = new ExactDivisor(this.ring, previousPivot);
            for (var row = isReduced ? 0 : step + 1; row < rows.Length; row++)
                if (row != step)
                    this.EliminateRow(rows[row], rows[step], position.Column, divisor);

            // By now, all pivots before are the same as the new one:
            for (var index = 0; isReduced && index < pivotColumns.Count; index++)
                rows[index][pivotColumns[index]] = pivot;

            pivotColumns.Add(position.Column);
            previousPivot = pivot;
        }

        return new(rows, previousPivot, pivotColumns, rowFactors, hasOddSwaps);
    }

    private void EliminateRow(ExactPolynomial[] row, ExactPolynomial[] pivotRow, int pivotColumn, ExactDivisor divisor)
    {
        var pivot = pivotRow[pivotColumn];
        var factor = row[pivotColumn];
        for (var column = 0; column < row.Length; column++)
            if (column != pivotColumn)
                row[column] = divisor.Divide(this.ring.DifferenceOfProducts(pivot, row[column], factor, pivotRow[column])) ?? throw new InvalidOperationException("A step of the elimination left a remainder.");

        row[pivotColumn] = ExactPolynomial.ZERO;
    }

    /// <summary>
    /// Finds the simplest entry other than 0 from a row on. A number comes first, since it needs no condition.
    /// </summary>
    private MatrixPosition? FindPivot(ExactPolynomial[][] rows, int firstRow, IEnumerable<int> columns) => columns
        .SelectMany(column => Enumerable.Range(firstRow, rows.Length - firstRow).Select(row => new MatrixPosition(row, column)))
        .Where(position => !rows[position.Row][position.Column].IsZero)
        .OrderBy(position => arithmetic.DependsOnVariables(rows[position.Row][position.Column]))
        .ThenBy(position => rows[position.Row][position.Column].HasUnknowns)
        .ThenBy(position => rows[position.Row][position.Column].Terms.Count)
        .ThenBy(position => rows[position.Row][position.Column].Terms.Values.Max(coefficient => coefficient.GetBitLength()))
        .Cast<MatrixPosition?>()
        .FirstOrDefault(position => !arithmetic.ZeroTest.IsZero(rows[position!.Value.Row][position.Value.Column]));

    /// <summary>
    /// Multiplies a row by the common multiple of its denominators.
    /// </summary>
    private ExactPolynomial[] WithoutDenominators(ExactMatrix matrix, int row, out ExactPolynomial factor)
    {
        var entries = Enumerable.Range(0, matrix.ColumnCount).Select(column => matrix[row, column]).ToList();
        var multiple = entries.Select(entry => entry.Denominator).Distinct().Aggregate(ExactPolynomial.ONE, this.CommonMultipleOf);
        factor = multiple;
        return [..entries.Select(entry => entry.IsZero ? ExactPolynomial.ZERO : this.ring.Multiply(entry.Numerator, new ExactDivisor(this.ring, entry.Denominator).Divide(multiple) ?? throw new InvalidOperationException("A denominator does not divide their common multiple.")))];
    }

    private ExactPolynomial CommonMultipleOf(ExactPolynomial first, ExactPolynomial second)
    {
        if (new ExactDivisor(this.ring, second).Divide(first) is not null)
            return first;

        if (new ExactDivisor(this.ring, first).Divide(second) is not null)
            return second;

        return this.ring.Multiply(first, second.WithoutFactor(BigInteger.GreatestCommonDivisor(first.Content, second.Content), ExactMonomial.ONE));
    }

    /// <summary>
    /// Refuses a matrix whose minors may become too long, before anything is computed.
    /// </summary>
    /// <remarks>
    /// Hadamard: no determinant is larger than the product of the lengths of its rows. The same holds for the coefficients of
    /// its polynomial, when the size of an entry is the sum of its coefficients.
    /// </remarks>
    private static void CheckDigits(IEnumerable<ExactPolynomial[]> rows, ExactRing ring)
    {
        var digits = rows.Sum(row =>
        {
            var logarithms = row.Where(entry => !entry.IsZero).Select(entry => 2 * SizeOf(entry, ring)).ToList();
            return logarithms.Count == 0 ? 0 : (logarithms.Max() + Math.Log10(logarithms.Sum(logarithm => Math.Pow(10, logarithm - logarithms.Max())))) / 2;
        });

        if (digits > MathLimits.MAX_MATRIX_DIGITS)
            throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"The exact result may contain numbers with about {digits:N0} digits, but at most {MathLimits.MAX_MATRIX_DIGITS:N0} are computed with matrices. The digits of all rows add up."));
    }

    /// <summary>
    /// The decimal logarithm of the sum of all coefficients, with the value of the root each of them is multiplied by.
    /// </summary>
    private static double SizeOf(ExactPolynomial entry, ExactRing ring)
    {
        var logarithms = entry.Terms.Select(term => BigInteger.Log10(BigInteger.Abs(term.Value)) + BigInteger.Log10(ring.RadicandOf(term.Key.Roots)) / 2).ToList();
        var largest = logarithms.Max();
        return largest + Math.Log10(logarithms.Sum(logarithm => Math.Pow(10, logarithm - largest)));
    }
}