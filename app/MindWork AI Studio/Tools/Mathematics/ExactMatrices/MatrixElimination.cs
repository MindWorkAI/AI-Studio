using System.Globalization;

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
    /// Divides the columns of a reduced matrix by its denominator.
    /// </summary>
    /// <remarks>
    /// The columns searched for pivots get the zeros and ones of an echelon form, since an entry which is 0 only by its value still
    /// has terms.
    /// </remarks>
    /// <param name="reduced">The reduced matrix.</param>
    /// <param name="denominator">Its denominator, maybe in a simpler form.</param>
    /// <param name="pivotColumnCount">How many columns were searched for pivots.</param>
    /// <returns>All rows and columns, in lowest terms as far as ExactCancellation finds common factors.</returns>
    /// <exception cref="MathComputationException">The work exceeds the limit.</exception>
    public ExactMatrix Divide(ReducedMatrix reduced, ExactFraction denominator, int pivotColumnCount) => ExactMatrix.Of(reduced.Numerators.Count, reduced.Numerators[0].Count, (row, column) =>
    {
        if (column < pivotColumnCount)
        {
            if (row >= reduced.Rank || column < reduced.PivotColumns[row])
                return ExactFraction.ZERO;

            if (reduced.PivotColumns.Contains(column))
                return column == reduced.PivotColumns[row] ? ExactFraction.ONE : ExactFraction.ZERO;
        }

        return arithmetic.Cancellation.Cancel(arithmetic.Fractions.Divide(ExactFraction.Of(reduced.Numerators[row][column]), denominator));
    });

    /// <summary>
    /// The vectors which span the null space of a matrix, one for each column without a pivot: 1 there, 0 in the others, and in the pivot columns what makes up for it.
    /// </summary>
    /// <param name="echelon">The reduced row echelon form of the matrix, as Divide returned it.</param>
    /// <param name="pivotColumns">The column of each pivot, counted from 0.</param>
    /// <returns>The vectors, one in each column.</returns>
    public ExactMatrix NullSpaceOf(ExactMatrix echelon, IReadOnlyList<int> pivotColumns)
    {
        int[] others = [..Enumerable.Range(0, echelon.ColumnCount).Except(pivotColumns)];
        var steps = pivotColumns.Select(KeyValuePair.Create).ToDictionary();
        return ExactMatrix.Of(echelon.ColumnCount, others.Length, (row, column) =>
        {
            if (steps.TryGetValue(row, out var step))
                return arithmetic.Fractions.Subtract(ExactFraction.ZERO, echelon[step, others[column]]);

            return row == others[column] ? ExactFraction.ONE : ExactFraction.ZERO;
        });
    }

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

        int[] originalRows = [..Enumerable.Range(0, rows.Length)];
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
                (originalRows[step], originalRows[position.Row]) = (originalRows[position.Row], originalRows[step]);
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

        return new(rows, previousPivot, pivotColumns, originalRows[..pivotColumns.Count], rowFactors, hasOddSwaps);
    }

    private void EliminateRow(ExactPolynomial[] row, ExactPolynomial[] pivotRow, int pivotColumn, ExactDivisor divisor)
    {
        var pivot = pivotRow[pivotColumn];
        var factor = row[pivotColumn];
        for (var column = 0; column < row.Length; column++)
            // The matrix of a system of equations consists of zeros for the most part, and these stay:
            if (column != pivotColumn && !(row[column].IsZero && (factor.IsZero || pivotRow[column].IsZero)))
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
        var entries = matrix.RowAt(row);
        var denominator = arithmetic.Fractions.CommonDenominatorOf(entries);
        factor = denominator;
        return [..entries.Select(entry => arithmetic.Fractions.NumeratorOver(entry, denominator))];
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
        var digits = rows.Sum(row => Math.Max(ExactRing.SumOfPowers(row.Where(entry => !entry.IsZero).Select(entry => 2 * ring.DigitsOf(entry))) / 2, 0));
        if (digits > MathLimits.MAX_MATRIX_DIGITS)
            throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"The exact result may contain numbers with about {digits:N0} digits, but the tool computes with at most {MathLimits.MAX_MATRIX_DIGITS:N0}. The digits of all rows of a matrix, or of all equations of a system, add up."));
    }
}