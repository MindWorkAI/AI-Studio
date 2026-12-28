using System.Numerics;

using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Checks the results of computations with matrices, entry by entry.
/// </summary>
/// <remarks>
/// It compares expressions with each other, never the fractions the results come from, so that a mistake of that arithmetic comes to
/// light. IdentityProver takes no whole matrix, and a single wrong entry settles the matter anyway.<br/><br/>
/// Make one for each call of a tool, and call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="check">Compares two expressions.</param>
/// <param name="issues">The issues of the result.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class MatrixCheck(SymbolicResultCheck check, List<string> issues, CancellationToken token)
{
    /// <summary>
    /// How many entries of each step of a power are compared when there are too many of them.
    /// </summary>
    private const int SAMPLED_ENTRIES = 5;

    /// <summary>
    /// How much more a comparison takes when roots, values such as pi, or variables are involved.
    /// </summary>
    private const int COST_OF_OTHER_THAN_FRACTIONS = 4;

    private static readonly Entity ZERO = Entity.Number.Integer.Zero;

    /// <summary>
    /// Compares every entry of a result with what defines it.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <param name="shape">What the result is.</param>
    /// <param name="definitionOf">The entry of a row and a column by definition, both counted from 0.</param>
    /// <returns>What the check found.</returns>
    public SymbolicVerification IsDefinedBy(MatrixOperand result, LinearAlgebraShape shape, Func<int, int, Entity> definitionOf) => this.CheckEntries(result.RowCount, result.ColumnCount, (row, column) =>
        check.Holds(definitionOf(row, column), result[row, column], MatrixResultWriter.NameOf(shape, result.ColumnCount, row * result.ColumnCount + column), "its value by definition", "the computed one"));

    /// <summary>
    /// Checks the products which lead to a power, as many entries of each one as the limit allows.
    /// </summary>
    /// <param name="steps">The products.</param>
    /// <returns>What the check found, at most passed when it left entries out.</returns>
    public SymbolicVerification AreProducts(IReadOnlyList<MatrixProduct> steps)
    {
        var cost = steps.Sum(step => (long)step.Product.Entries.Count * (IsOfFractions(step.Left) && IsOfFractions(step.Right) ? 1 : COST_OF_OTHER_THAN_FRACTIONS));
        var isSampled = cost > MathLimits.MAX_MATRIX_COMPARISONS;
        var verification = SymbolicVerification.PROVED;
        foreach (var step in steps)
        {
            verification = SymbolicResultCheck.Combined(verification, this.IsProduct(step, isSampled));
            if (verification is SymbolicVerification.FAILED)
                return verification;
        }

        if (!isSampled)
            return verification;

        issues.Add("The tool checked only some of the entries, since the power takes many steps.");
        return SymbolicResultCheck.Combined(verification, SymbolicVerification.PASSED);
    }

    /// <summary>
    /// An entry of a product by definition: the sum over the products of a row and a column.
    /// </summary>
    /// <param name="left">The left matrix.</param>
    /// <param name="right">The right matrix.</param>
    /// <param name="row">The row, counted from 0.</param>
    /// <param name="column">The column, counted from 0.</param>
    /// <returns>The entry.</returns>
    public static Entity ProductAt(MatrixOperand left, MatrixOperand right, int row, int column) => Enumerable.Range(0, left.ColumnCount)
        .Where(index => !left[row, index].Equals(ZERO) && !right[index, column].Equals(ZERO))
        .Select(index => left[row, index] * right[index, column])
        .DefaultIfEmpty(ZERO)
        .Aggregate((sum, product) => sum + product);

    private SymbolicVerification IsProduct(MatrixProduct step, bool isSampled) => this.CheckEntries(step.Product.RowCount, step.Product.ColumnCount, (row, column) =>
        check.Holds(ProductAt(step.Left, step.Right, row, column), step.Product[row, column], "A step of the power", $"its entry in row {row + 1}, column {column + 1} by definition", "the computed one"), isSampled);

    private SymbolicVerification CheckEntries(int rowCount, int columnCount, Func<int, int, SymbolicVerification> checkEntry, bool isSampled = false)
    {
        // A step without a common divisor with the number of entries comes to different rows and columns:
        var count = rowCount * columnCount;
        var step = 1;
        if (isSampled && count > SAMPLED_ENTRIES)
            for (step = count / SAMPLED_ENTRIES + 1; !BigInteger.GreatestCommonDivisor(step, count).IsOne; step++)
            {
            }

        var verification = SymbolicVerification.PROVED;
        for (var number = 0; number < (isSampled ? Math.Min(SAMPLED_ENTRIES, count) : count) && verification is not SymbolicVerification.FAILED; number++)
        {
            token.ThrowIfCancellationRequested();
            var index = number * step % count;
            verification = SymbolicResultCheck.Combined(verification, checkEntry(index / columnCount, index % columnCount));
        }

        return verification;
    }

    private static bool IsOfFractions(MatrixOperand matrix) => matrix.Entries.All(entry => entry is Entity.Number.Rational);
}