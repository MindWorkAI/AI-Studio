using System.Numerics;

using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Checks determinants, and whether a matrix has one other than 0, which the rank depends on.
/// </summary>
/// <remarks>
/// Up to four rows, the definition has 24 products at most. Beyond that, AngouriMath computes the determinant of a matrix of
/// fractions once more, with an elimination of its own. Any other matrix is compared at a few points, with decimals. The same holds
/// for a characteristic polynomial.<br/><br/>
/// Call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="check">Compares two expressions.</param>
/// <param name="issues">The issues of the result.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class DeterminantCheck(SymbolicResultCheck check, List<string> issues, CancellationToken token)
{
    /// <summary>
    /// The most rows for which the determinant is compared with its definition.
    /// </summary>
    private const int MAX_ROWS_FOR_DEFINITION = 4;

    /// <summary>
    /// At how many points a determinant with variables is compared.
    /// </summary>
    private const int COMPARED_POINTS = 3;

    /// <summary>
    /// How many points are tried until enough of them give every entry a value.
    /// </summary>
    private const int MAX_POINTS = 6;

    /// <summary>
    /// How many digits an issue shows of two determinants which differ.
    /// </summary>
    private const int SHOWN_DIGITS = 6;

    private static readonly Entity ZERO = Entity.Number.Integer.Zero;

    /// <summary>
    /// The precisions a determinant is computed with. The second one counts when the first leaves nothing but rounding.
    /// </summary>
    private static readonly int[] PRECISIONS = [60, 200];

    /// <summary>
    /// Checks a determinant.
    /// </summary>
    /// <param name="matrix">The matrix, with as many rows as columns.</param>
    /// <param name="determinant">What the tool computed.</param>
    /// <returns>What the check found.</returns>
    public SymbolicVerification IsDeterminant(MatrixOperand matrix, Entity determinant)
    {
        if (matrix.RowCount <= MAX_ROWS_FOR_DEFINITION)
            return check.Holds(DefinitionOf(matrix, 0, [..Enumerable.Range(0, matrix.ColumnCount)]), determinant, "The result", "the determinant by definition", "the computed one");

        if (FractionsAt(matrix, new Dictionary<Entity.Variable, Entity>()) is { } fractions)
            return check.Holds(fractions.Determinant!, determinant, "The result", "the determinant by another method", "the computed one");

        var points = PointsFor(matrix);
        var compared = 0;
        foreach (var point in points)
        {
            token.ThrowIfCancellationRequested();
            var outcome = this.CompareAt(point, matrix, determinant);
            if (outcome is SymbolicVerification.FAILED)
                return outcome;

            if (outcome is SymbolicVerification.PASSED && ++compared == Math.Min(points.Count, COMPARED_POINTS))
                return outcome;
        }

        return SymbolicVerification.NOT_POSSIBLE;
    }

    /// <summary>
    /// Checks a characteristic polynomial, i.e., the determinant of the variable times the identity matrix minus the matrix.
    /// </summary>
    /// <remarks>
    /// It begins with a power of the variable whose exponent is the number of rows, without a number in front of it. So its values at as
    /// many points as there are rows leave only one such polynomial, and comparing the two proves the result.
    /// </remarks>
    /// <param name="shifted">The matrix minus the variable times the identity matrix. Its determinant differs from the polynomial by the sign when the number of rows is odd.</param>
    /// <param name="variable">The variable of the polynomial.</param>
    /// <param name="polynomial">What the tool computed.</param>
    /// <returns>What the check found.</returns>
    public SymbolicVerification IsCharacteristicPolynomial(MatrixOperand shifted, Entity.Variable variable, Entity polynomial)
    {
        if (shifted.RowCount > MAX_ROWS_FOR_DEFINITION)
        {
            if (WorkOfInterpolation(shifted.RowCount, polynomial) > MathLimits.MAX_POLYNOMIAL_PROOF_WORK)
            {
                if (this.CompareFractionsAt(shifted, variable, polynomial) is { } outcome)
                    return outcome;
            }
            else if (this.InterpolateFrom(shifted, variable) is { } interpolated)
                return check.Holds(interpolated, polynomial, "The result", "the polynomial by another method", "the computed one");
        }

        return this.IsDeterminant(shifted, WithSignOf(shifted, polynomial));
    }

    /// <summary>
    /// Checks whether the determinant of a matrix is not 0, or not for all values of its variables.
    /// </summary>
    /// <param name="matrix">The matrix, with as many rows as columns. Without any, the determinant is 1.</param>
    /// <returns>Proved when it is a fraction other than 0 at a point, passed when its digits say so, and otherwise not possible.</returns>
    public SymbolicVerification IsOtherThanZero(MatrixOperand matrix)
    {
        if (matrix.RowCount == 0)
            return SymbolicVerification.PROVED;

        foreach (var point in PointsFor(matrix))
        {
            token.ThrowIfCancellationRequested();
            if (FractionsAt(matrix, point) is { } fractions)
            {
                if (!ZERO.Equals(fractions.Determinant))
                    return SymbolicVerification.PROVED;

                continue;
            }

            foreach (var precision in PRECISIONS)
                if (SampledMatrix.Of(matrix, point, precision) is { } sample && SizeOf(sample.Determinant()).CompareTo(SmallestCertainValueOf(sample, precision)) > 0)
                    return SymbolicVerification.PASSED;
        }

        return SymbolicVerification.NOT_POSSIBLE;
    }

    /// <summary>
    /// The points a matrix is evaluated at: a single one without variables, since all of them would be the same.
    /// </summary>
    private static List<IReadOnlyDictionary<Entity.Variable, Entity>> PointsFor(MatrixOperand matrix)
    {
        var variables = matrix.Entries.SelectMany(MathVariables.FreeIn).Distinct().OrderBy(variable => variable.Name, StringComparer.Ordinal).ToArray();
        return [..Enumerable.Range(0, variables.Length == 0 ? 1 : MAX_POINTS).Select(point => NumericCheck.SampleAssignment(point, variables))];
    }

    /// <summary>
    /// The matrix at a point when all of its entries are fractions there.
    /// </summary>
    private static Entity.Matrix? FractionsAt(MatrixOperand matrix, IReadOnlyDictionary<Entity.Variable, Entity> point)
    {
        var values = new Entity[matrix.RowCount, matrix.ColumnCount];
        for (var row = 0; row < matrix.RowCount; row++)
            for (var column = 0; column < matrix.ColumnCount; column++)
            {
                var value = NumericCheck.Substitute(matrix[row, column], point);
                if (!NumericEvaluator.IsExactArithmetic(value) || value.InnerSimplified is not Entity.Number.Rational { IsFinite: true } fraction)
                    return null;

                values[row, column] = fraction;
            }

        return MathS.Matrix(values);
    }

    /// <summary>
    /// The determinant which goes with a characteristic polynomial.
    /// </summary>
    private static Entity WithSignOf(MatrixOperand shifted, Entity polynomial) => shifted.RowCount % 2 == 0 ? polynomial : -polynomial;

    /// <summary>
    /// Compares a characteristic polynomial with the determinants at a few points, exactly: with a thousand digits, AngouriMath takes a decimal for infinite.
    /// </summary>
    /// <returns>Passed, since there are fewer points than rows, or null when an entry is no fraction.</returns>
    private SymbolicVerification? CompareFractionsAt(MatrixOperand shifted, Entity.Variable variable, Entity polynomial)
    {
        for (var point = 1; point <= COMPARED_POINTS; point++)
        {
            token.ThrowIfCancellationRequested();
            var number = (Entity)(point % 2 == 0 ? -point : point);
            if (FractionsAt(shifted, new Dictionary<Entity.Variable, Entity> { [variable] = number })?.Determinant is not { } determinant)
                return null;

            if (check.Holds(determinant, WithSignOf(shifted, polynomial).Substitute(variable, number), "The result", "the determinant at a point", "the computed one") is SymbolicVerification.FAILED)
                return SymbolicVerification.FAILED;
        }

        return SymbolicVerification.PASSED;
    }

    /// <summary>
    /// How much work it is to compute a characteristic polynomial from its values: each of them takes a determinant of its own, whose steps get slower with the digits.
    /// </summary>
    private static double WorkOfInterpolation(int rowCount, Entity polynomial)
    {
        var digits = polynomial.Nodes.OfType<Entity.Number.Rational>().Max(number => BigInteger.Log10(BigInteger.Abs(number.ERational.Numerator.ToBigInteger()) + BigInteger.One) + BigInteger.Log10(number.ERational.Denominator.ToBigInteger()));
        return Math.Pow(rowCount, 4) * digits;
    }

    /// <summary>
    /// Computes the characteristic polynomial of a matrix of fractions from its values at 0, 1, 2, and so on.
    /// </summary>
    /// <returns>The polynomial in the form of Newton, or null when an entry is no fraction.</returns>
    private Entity? InterpolateFrom(MatrixOperand shifted, Entity.Variable variable)
    {
        // What is left without the highest power is a polynomial of a smaller degree:
        var count = shifted.RowCount;
        var numerators = new BigInteger[count];
        var denominators = new BigInteger[count];
        for (var point = 0; point < count; point++)
        {
            token.ThrowIfCancellationRequested();
            if (FractionsAt(shifted, new Dictionary<Entity.Variable, Entity> { [variable] = point })?.Determinant is not Entity.Number.Rational value)
                return null;

            denominators[point] = value.ERational.Denominator.ToBigInteger();
            numerators[point] = value.ERational.Numerator.ToBigInteger() * (count % 2 == 0 ? 1 : -1) - BigInteger.Pow(point, count) * denominators[point];
        }

        var denominator = denominators.Aggregate((all, one) => all / BigInteger.GreatestCommonDivisor(all, one) * one);
        for (var point = 0; point < count; point++)
            numerators[point] *= denominator / denominators[point];

        // The differences of neighboring values, those of the differences, and so on, each divided by one more factor of the factorial:
        for (var order = 1; order < count; order++)
            for (var point = count - 1; point >= order; point--)
                numerators[point] -= numerators[point - 1];

        var sum = ZERO;
        for (var order = count - 1; order >= 0; order--)
        {
            var factorial = Enumerable.Range(1, order).Aggregate(BigInteger.One, (product, factor) => product * factor);
            sum = ExactWriter.NumberOf(numerators[order], denominator * factorial) + (variable - order) * sum;
        }

        return MathS.Pow(variable, count) + sum;
    }

    /// <summary>
    /// The determinant by definition, along the first row which is left: the sum over all permutations.
    /// </summary>
    private static Entity DefinitionOf(MatrixOperand matrix, int row, IReadOnlyList<int> columns)
    {
        if (row == matrix.RowCount)
            return Entity.Number.Integer.One;

        var sum = ZERO;
        for (var index = 0; index < columns.Count; index++)
        {
            var column = columns[index];
            var entry = matrix[row, column];
            if (entry.Equals(ZERO))
                continue;

            var product = entry * DefinitionOf(matrix, row + 1, [..columns.Where(other => other != column)]);
            sum = index % 2 == 0 ? sum + product : sum - product;
        }

        return sum;
    }

    private SymbolicVerification CompareAt(IReadOnlyDictionary<Entity.Variable, Entity> point, MatrixOperand matrix, Entity determinant)
    {
        foreach (var precision in PRECISIONS)
        {
            if (SampledMatrix.Of(matrix, point, precision) is not { } sample || SampledMatrix.ValueAt(determinant, point, precision) is not { } claimed)
                return SymbolicVerification.NOT_POSSIBLE;

            var value = sample.Determinant();
            var smallest = SmallestCertainValueOf(sample, precision);
            if (NumericCheck.DistanceBetween(value, claimed, EContext.ForPrecision(precision)).CompareTo(smallest) > 0)
            {
                issues.Add($"The result does not hold: at one of the points the tool compared, the determinant is {MathFormatting.FormatNumber(value, SHOWN_DIGITS)}, and the computed one {MathFormatting.FormatNumber(claimed, SHOWN_DIGITS)}.");
                return SymbolicVerification.FAILED;
            }

            if (determinant.Equals(ZERO) || SizeOf(claimed).CompareTo(smallest) > 0)
                return SymbolicVerification.PASSED;
        }

        // Both are so small that nothing but rounding is left of them:
        return SymbolicVerification.NOT_POSSIBLE;
    }

    /// <summary>
    /// The smallest value a determinant may have without being nothing but rounding: half of the digits is kept in reserve.
    /// </summary>
    private static EDecimal SmallestCertainValueOf(SampledMatrix sample, int precision) => sample.Bound().Multiply(EDecimal.Create(1, -precision / 2), EContext.ForPrecision(precision));

    private static EDecimal SizeOf(Entity.Number.Complex value) => NumericCheck.DistanceBetween(value, Entity.Number.Integer.Zero, EContext.ForPrecision(PRECISIONS[^1]));
}