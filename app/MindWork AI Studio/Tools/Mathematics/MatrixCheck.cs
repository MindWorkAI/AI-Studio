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
    /// Compares every entry of a product with what it has to be, such as 1 or 0 for a matrix and its inverse.
    /// </summary>
    /// <param name="matrix">The matrix on the left side.</param>
    /// <param name="factor">What the matrix is multiplied by, which is what the check is about.</param>
    /// <param name="subject">What an issue calls the factor, e.g., The inverse.</param>
    /// <param name="expectedAt">The entry of a row and a column the product must have, both counted from 0.</param>
    /// <returns>What the check found.</returns>
    public SymbolicVerification HasProduct(MatrixOperand matrix, MatrixOperand factor, string subject, Func<int, int, Entity> expectedAt) => this.CheckEntries(matrix.RowCount, factor.ColumnCount, (row, column) =>
        check.Holds(ProductAt(matrix, factor, row, column), expectedAt(row, column), subject, $"the entry in {NameOf(row, factor, column)} of the matrix multiplied by it", "the expected one"));

    /// <summary>
    /// Checks whether some columns of a matrix are the sums of others which a computation found.
    /// </summary>
    /// <param name="matrix">The matrix.</param>
    /// <param name="basis">The columns the others are made of, counted from 0.</param>
    /// <param name="others">The other columns, counted from 0.</param>
    /// <param name="coefficients">How often each column of the basis is a part of each of the others.</param>
    /// <returns>What the check found.</returns>
    public SymbolicVerification SpansTheOthers(MatrixOperand matrix, IReadOnlyList<int> basis, IReadOnlyList<int> others, MatrixOperand coefficients)
    {
        var columns = matrix.Part([..Enumerable.Range(0, matrix.RowCount)], basis);
        return this.CheckEntries(matrix.RowCount, others.Count, (row, index) =>
            check.Holds(matrix[row, others[index]], ProductAt(columns, coefficients, row, index), "The result", $"the entry in {NameOf(row, matrix, others[index])} of the matrix", "the one which follows from the pivot columns"));
    }

    /// <summary>
    /// Checks whether the equations of a system contradict each other: multiplied by the weights and added up, they have to say 0 = 1.
    /// </summary>
    /// <param name="matrix">The coefficients of the unknowns, one row for each equation.</param>
    /// <param name="rightSide">The right side of the equations, a single column.</param>
    /// <param name="weights">What each equation is multiplied by, a single row.</param>
    /// <returns>What the check found.</returns>
    public SymbolicVerification IsContradiction(MatrixOperand matrix, MatrixOperand rightSide, MatrixOperand weights)
    {
        const string SUBJECT = "The contradiction between the equations";
        var isRightSideOne = check.Holds(ProductAt(weights, rightSide, 0, 0), Entity.Number.Integer.One, SUBJECT, "the right side of their weighted sum", "the expected one");
        return SymbolicResultCheck.Combined(isRightSideOne, this.CheckEntries(1, matrix.ColumnCount, (_, column) =>
            check.Holds(ProductAt(weights, matrix, 0, column), ZERO, SUBJECT, $"the coefficient of unknown {column + 1} in their weighted sum", "the expected one")));
    }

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

    /// <summary>
    /// An entry of the identity matrix.
    /// </summary>
    /// <param name="row">The row, counted from 0.</param>
    /// <param name="column">The column, counted from 0.</param>
    /// <returns>1 on the diagonal, and 0 everywhere else.</returns>
    public static Entity IdentityAt(int row, int column) => row == column ? Entity.Number.Integer.One : ZERO;

    private static string NameOf(int row, MatrixOperand matrix, int column) => matrix.ColumnCount == 1 ? $"row {row + 1}" : $"row {row + 1}, column {column + 1}";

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