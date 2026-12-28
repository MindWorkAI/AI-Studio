using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;
using AngouriMath.Core;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Computes with matrices exactly, checks each result, and gives its decimals.
/// </summary>
/// <remarks>
/// ExactMatrices computes the results, and MatrixCheck compares each one with what defines it, such as the sums of the products for
/// a product. The two have nothing in common but the entries: the check starts from the expressions as they were read, and lets
/// SymbolicResultCheck decide. None of the operations AngouriMath has itself is used for a result, see
/// AngouriMathMatrixBehaviorTests.<br/><br/>
/// The size of a matrix bounds the work, together with that of its result, never the time, see MathLimits. What follows from the
/// rank of a matrix is in LinearSystemAlgebra.<br/><br/>
/// The entries come from VectorEntryReader, and the caller makes sure that the matrices fit the operation, and that all rows of a
/// matrix are equally long. Entries may be complex, since no operation depends on a conjugation. Make one for each call of a tool,
/// and call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="domain">Whether the variables stand for real or for complex numbers. Complex ones are needed as soon as an entry is not real.</param>
/// <param name="doubtfulValues">Counts the values of the call which take many digits.</param>
/// <param name="issues">The issues of the result.</param>
/// <param name="logger">Hears about proofs which contradict the values of the expressions.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class MatrixAlgebra(Domain domain, DoubtfulValues doubtfulValues, List<string> issues, ILogger logger, CancellationToken token)
{
    private readonly MatrixWorkspace workspace = new(domain, doubtfulValues, issues, logger, token);

    /// <summary>
    /// Adds two matrices.
    /// </summary>
    /// <param name="first">The rows of one matrix.</param>
    /// <param name="second">The rows of the other matrix, which has as many rows and columns.</param>
    /// <returns>The sum.</returns>
    /// <exception cref="MathComputationException">A matrix or the result is too large.</exception>
    public LinearAlgebraResult Add(IReadOnlyList<IReadOnlyList<Entity>> first, IReadOnlyList<IReadOnlyList<Entity>> second)
    {
        var one = this.workspace.Read(first);
        var other = this.workspace.ReadSecond(second);
        return this.ResultOf(this.Matrices.Add(one.Exact, other.Exact), LinearAlgebraShape.MATRIX, (row, column) => one[row, column] + other[row, column]);
    }

    /// <summary>
    /// Subtracts one matrix from another one.
    /// </summary>
    /// <param name="first">The rows of the matrix to subtract from.</param>
    /// <param name="second">The rows of the matrix which is subtracted. It has as many rows and columns.</param>
    /// <returns>The difference.</returns>
    /// <exception cref="MathComputationException">A matrix or the result is too large.</exception>
    public LinearAlgebraResult Subtract(IReadOnlyList<IReadOnlyList<Entity>> first, IReadOnlyList<IReadOnlyList<Entity>> second)
    {
        var one = this.workspace.Read(first);
        var other = this.workspace.ReadSecond(second);
        return this.ResultOf(this.Matrices.Subtract(one.Exact, other.Exact), LinearAlgebraShape.MATRIX, (row, column) => one[row, column] - other[row, column]);
    }

    /// <summary>
    /// Multiplies every entry of a matrix by the same factor.
    /// </summary>
    /// <param name="rows">The rows of the matrix.</param>
    /// <param name="factor">The factor.</param>
    /// <returns>The multiple.</returns>
    /// <exception cref="MathComputationException">The matrix or the result is too large.</exception>
    public LinearAlgebraResult Scale(IReadOnlyList<IReadOnlyList<Entity>> rows, Entity factor)
    {
        var matrix = this.workspace.Read(rows);
        return this.ResultOf(this.Matrices.Scale(matrix.Exact, this.workspace.Arithmetic.Reader.Read(factor)), LinearAlgebraShape.MATRIX, (row, column) => factor * matrix[row, column]);
    }

    /// <summary>
    /// Multiplies two matrices.
    /// </summary>
    /// <param name="first">The rows of the left matrix.</param>
    /// <param name="second">The rows of the right matrix, as many as the left one has columns.</param>
    /// <returns>The product.</returns>
    /// <exception cref="MathComputationException">A matrix or the result is too large.</exception>
    public LinearAlgebraResult Multiply(IReadOnlyList<IReadOnlyList<Entity>> first, IReadOnlyList<IReadOnlyList<Entity>> second)
    {
        var left = this.workspace.Read(first);
        var right = this.workspace.ReadSecond(second);
        return this.ResultOf(this.Matrices.Multiply(left.Exact, right.Exact), LinearAlgebraShape.MATRIX, (row, column) => MatrixCheck.ProductAt(left, right, row, column));
    }

    /// <summary>
    /// Multiplies a matrix by a vector on its right side.
    /// </summary>
    /// <param name="rows">The rows of the matrix.</param>
    /// <param name="vector">The vector, with as many entries as the matrix has columns.</param>
    /// <returns>The product, a vector.</returns>
    /// <exception cref="MathComputationException">The matrix, the vector, or the result is too large.</exception>
    public LinearAlgebraResult MultiplyByVector(IReadOnlyList<IReadOnlyList<Entity>> rows, IReadOnlyList<Entity> vector)
    {
        var matrix = this.workspace.Read(rows);
        var column = this.workspace.ReadVector(vector);
        return this.ResultOf(this.Matrices.Multiply(matrix.Exact, column.Exact), LinearAlgebraShape.VECTOR, (row, _) => MatrixCheck.ProductAt(matrix, column, row, 0));
    }

    /// <summary>
    /// Turns the rows of a matrix into columns.
    /// </summary>
    /// <param name="rows">The rows of the matrix.</param>
    /// <returns>The transposed matrix.</returns>
    /// <exception cref="MathComputationException">The matrix or the result is too large.</exception>
    public LinearAlgebraResult Transpose(IReadOnlyList<IReadOnlyList<Entity>> rows)
    {
        var matrix = this.workspace.Read(rows);
        return this.ResultOf(matrix.Exact.Transposed(), LinearAlgebraShape.MATRIX, (row, column) => matrix[column, row]);
    }

    /// <summary>
    /// Adds up the diagonal of a matrix.
    /// </summary>
    /// <param name="rows">The rows of the matrix, as many as it has columns.</param>
    /// <returns>The trace, a number.</returns>
    /// <exception cref="MathComputationException">The matrix or the result is too large.</exception>
    public LinearAlgebraResult Trace(IReadOnlyList<IReadOnlyList<Entity>> rows)
    {
        var matrix = this.workspace.Read(rows);
        var diagonal = Enumerable.Range(0, matrix.RowCount).ToList();
        var trace = this.workspace.Arithmetic.Cancellation.Cancel(diagonal.Select(index => matrix.Exact[index, index]).Aggregate(this.workspace.Arithmetic.Fractions.Add));
        return this.ResultOf(ExactMatrix.Of(1, 1, (_, _) => trace), LinearAlgebraShape.NUMBER, (_, _) => diagonal.Select(index => matrix[index, index]).Aggregate((sum, entry) => sum + entry));
    }

    /// <summary>
    /// Computes the determinant of a matrix.
    /// </summary>
    /// <param name="rows">The rows of the matrix, as many as it has columns.</param>
    /// <returns>The determinant, a number.</returns>
    /// <exception cref="MathComputationException">The matrix or the result is too large.</exception>
    public LinearAlgebraResult Determinant(IReadOnlyList<IReadOnlyList<Entity>> rows)
    {
        var matrix = this.workspace.Read(rows);
        var determinant = this.workspace.Elimination.DeterminantOf(matrix.Exact);
        var result = this.workspace.Writer.Write(ExactMatrix.Of(1, 1, (_, _) => determinant));
        return this.workspace.ResultOf(result, LinearAlgebraShape.NUMBER, () => this.workspace.Determinants.IsDeterminant(matrix, result.Entries[0]));
    }

    /// <summary>
    /// Inverts a matrix.
    /// </summary>
    /// <param name="rows">The rows of the matrix, as many as it has columns.</param>
    /// <returns>The inverse.</returns>
    /// <exception cref="MathComputationException">The matrix has no inverse, or it or the result is too large.</exception>
    public LinearAlgebraResult Invert(IReadOnlyList<IReadOnlyList<Entity>> rows)
    {
        var matrix = this.workspace.Read(rows);
        var inverse = this.InverseOf(matrix, out var pivot);
        return this.InversePowerOf(matrix, inverse, inverse, pivot, []);
    }

    /// <summary>
    /// Raises a matrix to a power.
    /// </summary>
    /// <remarks>
    /// It squares the matrix again and again, and each step is checked as a product of its own. A negative exponent does the same
    /// with the inverse.
    /// </remarks>
    /// <param name="rows">The rows of the matrix, as many as it has columns.</param>
    /// <param name="exponent">The exponent.</param>
    /// <returns>The power, which is the identity matrix for the exponent 0.</returns>
    /// <exception cref="MathComputationException">The matrix has no inverse for a negative exponent, or it or the result is too large.</exception>
    public LinearAlgebraResult Power(IReadOnlyList<IReadOnlyList<Entity>> rows, int exponent)
    {
        var matrix = this.workspace.Read(rows);
        if (exponent == 0)
            return this.ResultOf(ExactMatrix.Identity(matrix.RowCount), LinearAlgebraShape.MATRIX, (row, column) => MatrixCheck.IdentityAt(row, column));

        var steps = new List<MatrixProduct>();
        if (exponent < 0)
        {
            var inverse = this.InverseOf(matrix, out var pivot);
            return this.InversePowerOf(matrix, inverse, this.PowerOf(inverse, -exponent, steps), pivot, steps);
        }

        if (exponent == 1)
            return this.ResultOf(matrix.Exact, LinearAlgebraShape.MATRIX, (row, column) => matrix[row, column]);

        var power = this.PowerOf(matrix, exponent, steps);
        return this.workspace.ResultOf(power, LinearAlgebraShape.MATRIX, () => this.workspace.Check.AreProducts(steps));
    }

    private MatrixArithmetic Matrices => this.workspace.Matrices;

    private MatrixOperand InverseOf(MatrixOperand matrix, out ExactFraction pivot)
    {
        var size = matrix.RowCount;
        var reduced = this.workspace.Elimination.Reduce(matrix.Exact.With(ExactMatrix.Identity(size)), size);
        if (reduced.Rank < size)
            throw new MathComputationException(this.workspace.Arithmetic.IsCertain
                ? "The matrix has no inverse: its determinant is 0."
                : "The tool finds no inverse of the matrix: its determinant evaluates to 0 with hundreds of digits, although the tool cannot show that it is exactly 0.");

        pivot = this.workspace.Writer.Simplify(reduced.Denominator);
        int[] all = [..Enumerable.Range(0, size)];
        return this.workspace.Writer.Write(this.workspace.Elimination.Divide(reduced, pivot, size).Part(all, [..all.Select(column => size + column)]));
    }

    /// <summary>
    /// The result of a computation with the inverse, which has to give the identity matrix together with the matrix.
    /// </summary>
    private LinearAlgebraResult InversePowerOf(MatrixOperand matrix, MatrixOperand inverse, MatrixOperand power, ExactFraction pivot, IReadOnlyList<MatrixProduct> steps) =>
        this.workspace.ResultOf(power, LinearAlgebraShape.MATRIX, pivot, "the matrix has no inverse", () =>
        {
            var verification = this.workspace.Check.HasProduct(matrix, inverse, "The inverse", MatrixCheck.IdentityAt);
            return verification is SymbolicVerification.FAILED ? verification : SymbolicResultCheck.Combined(verification, this.workspace.Check.AreProducts(steps));
        });

    /// <summary>
    /// Raises a matrix to a power of at least 1.
    /// </summary>
    private MatrixOperand PowerOf(MatrixOperand matrix, int exponent, List<MatrixProduct> steps)
    {
        this.Matrices.CheckPower(matrix.Exact, exponent);

        // From the second bit of the exponent on, each one squares the power, and multiplies it by the matrix when it is set:
        var power = matrix;
        for (var bit = int.Log2(exponent) - 1; bit >= 0; bit--)
        {
            power = this.MultiplyStep(power, power, steps);
            if ((exponent >> bit & 1) == 1)
                power = this.MultiplyStep(power, matrix, steps);
        }

        return power;
    }

    private MatrixOperand MultiplyStep(MatrixOperand left, MatrixOperand right, List<MatrixProduct> steps)
    {
        var product = this.workspace.Writer.Write(this.Matrices.Multiply(left.Exact, right.Exact));
        steps.Add(new(left, right, product));
        return product;
    }

    /// <summary>
    /// Writes and checks a result whose entries are defined one by one.
    /// </summary>
    private LinearAlgebraResult ResultOf(ExactMatrix value, LinearAlgebraShape shape, Func<int, int, Entity> definitionOf)
    {
        var result = this.workspace.Writer.Write(value);
        return this.workspace.ResultOf(result, shape, () => this.workspace.Check.IsDefinedBy(result, shape, definitionOf));
    }
}