using System.Globalization;

namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Adds and multiplies matrices.
/// </summary>
/// <remarks>
/// The caller makes sure that the matrices fit. Call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="arithmetic">The arithmetic the entries belong to.</param>
public sealed class MatrixArithmetic(ExactArithmetic arithmetic)
{
    /// <summary>
    /// Adds two matrices.
    /// </summary>
    /// <param name="first">One matrix.</param>
    /// <param name="second">The other matrix, with as many rows and columns.</param>
    /// <returns>The sum.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactMatrix Add(ExactMatrix first, ExactMatrix second) => ExactMatrix.Of(first.RowCount, first.ColumnCount, (row, column) => arithmetic.Fractions.Add(first[row, column], second[row, column]));

    /// <summary>
    /// Subtracts one matrix from another one.
    /// </summary>
    /// <param name="first">The matrix to subtract from.</param>
    /// <param name="second">The matrix which is subtracted, with as many rows and columns.</param>
    /// <returns>The difference.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactMatrix Subtract(ExactMatrix first, ExactMatrix second) => ExactMatrix.Of(first.RowCount, first.ColumnCount, (row, column) => arithmetic.Fractions.Subtract(first[row, column], second[row, column]));

    /// <summary>
    /// Multiplies every entry of a matrix by a number.
    /// </summary>
    /// <param name="matrix">The matrix.</param>
    /// <param name="factor">The number.</param>
    /// <returns>The multiple.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactMatrix Scale(ExactMatrix matrix, ExactFraction factor) => ExactMatrix.Of(matrix.RowCount, matrix.ColumnCount, (row, column) => arithmetic.Fractions.Multiply(factor, matrix[row, column]));

    /// <summary>
    /// Multiplies two matrices.
    /// </summary>
    /// <remarks>
    /// The rows of the first matrix and the columns of the second one lose their denominators beforehand, so that each entry takes a
    /// single division instead of one for each of its terms.
    /// </remarks>
    /// <param name="first">The left matrix.</param>
    /// <param name="second">The right matrix, with as many rows as the left one has columns.</param>
    /// <returns>The product, in lowest terms as far as ExactCancellation finds common factors.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactMatrix Multiply(ExactMatrix first, ExactMatrix second)
    {
        var rows = this.WithoutDenominators(first, out var rowDenominators);
        var columns = this.WithoutDenominators(second.Transposed(), out var columnDenominators);
        return ExactMatrix.Of(first.RowCount, second.ColumnCount, (row, column) =>
        {
            var numerator = arithmetic.Ring.SumOfProducts(rows[row].Zip(columns[column], KeyValuePair.Create));
            return arithmetic.Cancellation.Cancel(arithmetic.Fractions.Of(numerator, arithmetic.Ring.Multiply(rowDenominators[row], columnDenominators[column])));
        });
    }

    /// <summary>
    /// Refuses a power whose numbers may become too long, before anything is computed.
    /// </summary>
    /// <remarks>
    /// The numbers of a power are bounded by the power of the largest sum of a row, with one denominator for the whole matrix.
    /// </remarks>
    /// <param name="matrix">The matrix.</param>
    /// <param name="exponent">The exponent, at least 0.</param>
    /// <exception cref="MathComputationException">The numbers may get more than MathLimits.MAX_MATRIX_DIGITS digits.</exception>
    public void CheckPower(ExactMatrix matrix, int exponent)
    {
        var denominator = arithmetic.Fractions.CommonDenominatorOf(matrix.Entries);
        var rows = Enumerable.Range(0, matrix.RowCount).Select(row => ExactRing.SumOfPowers(matrix.RowAt(row)
            .Where(entry => !entry.IsZero)
            .Select(entry => arithmetic.Ring.DigitsOf(arithmetic.Fractions.NumeratorOver(entry, denominator)))));

        var digits = exponent * rows.Append(arithmetic.Ring.DigitsOf(denominator)).Max();
        if (digits > MathLimits.MAX_MATRIX_DIGITS)
            throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"The exact power may contain numbers with about {digits:N0} digits, but at most {MathLimits.MAX_MATRIX_DIGITS:N0} are computed with matrices."));
    }

    /// <summary>
    /// Multiplies each row by the common multiple of its denominators.
    /// </summary>
    private ExactPolynomial[][] WithoutDenominators(ExactMatrix matrix, out ExactPolynomial[] denominators)
    {
        ExactPolynomial[] multiples = [..Enumerable.Range(0, matrix.RowCount).Select(row => arithmetic.Fractions.CommonDenominatorOf(matrix.RowAt(row)))];
        denominators = multiples;
        return [..multiples.Select((multiple, row) => matrix.RowAt(row).Select(entry => arithmetic.Fractions.NumeratorOver(entry, multiple)).ToArray())];
    }
}