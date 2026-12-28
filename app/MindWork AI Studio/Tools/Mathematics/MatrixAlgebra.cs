using System.Globalization;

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
/// The size of a matrix bounds the work, together with that of its result, never the time, see MathLimits.<br/><br/>
/// The entries come from VectorEntryReader, and the caller makes sure that the matrices fit the operation, and that all rows of a
/// matrix are equally long. Entries may be complex, since no operation depends on a conjugation. Make one for each call of a tool,
/// and call it inside a computation of MathComputationService.
/// </remarks>
public sealed class MatrixAlgebra
{
    private const string MATRIX_NAME = "The matrix";

    private const string SECOND_MATRIX_NAME = "The second matrix";

    private const string VECTOR_NAME = "The vector";

    private readonly ExactArithmetic arithmetic;

    private readonly MatrixArithmetic matrices;

    private readonly MatrixResultWriter writer;

    private readonly MatrixCheck check;

    /// <summary>
    /// Creates the algebra for one call.
    /// </summary>
    /// <param name="domain">Whether the variables stand for real or for complex numbers. Complex ones are needed as soon as an entry is not real.</param>
    /// <param name="doubtfulValues">Counts the values of the call which take many digits.</param>
    /// <param name="issues">The issues of the result.</param>
    /// <param name="logger">Hears about proofs which contradict the values of the expressions.</param>
    /// <param name="token">The cancellation token of the computation.</param>
    public MatrixAlgebra(Domain domain, DoubtfulValues doubtfulValues, List<string> issues, ILogger logger, CancellationToken token)
    {
        this.arithmetic = new(domain, doubtfulValues, logger, token);
        this.matrices = new(this.arithmetic);
        this.writer = new(this.arithmetic, issues, token);
        this.check = new(new(domain, issues, logger), issues, token);
    }

    /// <summary>
    /// Adds two matrices.
    /// </summary>
    /// <param name="first">The rows of one matrix.</param>
    /// <param name="second">The rows of the other matrix, which has as many rows and columns.</param>
    /// <returns>The sum.</returns>
    /// <exception cref="MathComputationException">A matrix or the result is too large.</exception>
    public LinearAlgebraResult Add(IReadOnlyList<IReadOnlyList<Entity>> first, IReadOnlyList<IReadOnlyList<Entity>> second)
    {
        var one = this.Read(first, MATRIX_NAME);
        var other = this.Read(second, SECOND_MATRIX_NAME);
        return this.ResultOf(this.matrices.Add(one.Exact, other.Exact), LinearAlgebraShape.MATRIX, (row, column) => one[row, column] + other[row, column]);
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
        var one = this.Read(first, MATRIX_NAME);
        var other = this.Read(second, SECOND_MATRIX_NAME);
        return this.ResultOf(this.matrices.Subtract(one.Exact, other.Exact), LinearAlgebraShape.MATRIX, (row, column) => one[row, column] - other[row, column]);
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
        var matrix = this.Read(rows, MATRIX_NAME);
        return this.ResultOf(this.matrices.Scale(matrix.Exact, this.arithmetic.Reader.Read(factor)), LinearAlgebraShape.MATRIX, (row, column) => factor * matrix[row, column]);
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
        var left = this.Read(first, MATRIX_NAME);
        var right = this.Read(second, SECOND_MATRIX_NAME);
        return this.ResultOf(this.matrices.Multiply(left.Exact, right.Exact), LinearAlgebraShape.MATRIX, (row, column) => MatrixCheck.ProductAt(left, right, row, column));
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
        var matrix = this.Read(rows, MATRIX_NAME);
        var column = this.ReadVector(vector);
        return this.ResultOf(this.matrices.Multiply(matrix.Exact, column.Exact), LinearAlgebraShape.VECTOR, (row, _) => MatrixCheck.ProductAt(matrix, column, row, 0));
    }

    /// <summary>
    /// Turns the rows of a matrix into columns.
    /// </summary>
    /// <param name="rows">The rows of the matrix.</param>
    /// <returns>The transposed matrix.</returns>
    /// <exception cref="MathComputationException">The matrix or the result is too large.</exception>
    public LinearAlgebraResult Transpose(IReadOnlyList<IReadOnlyList<Entity>> rows)
    {
        var matrix = this.Read(rows, MATRIX_NAME);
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
        var matrix = this.Read(rows, MATRIX_NAME);
        var diagonal = Enumerable.Range(0, matrix.RowCount).ToList();
        var trace = this.arithmetic.Cancellation.Cancel(diagonal.Select(index => matrix.Exact[index, index]).Aggregate(this.arithmetic.Fractions.Add));
        return this.ResultOf(ExactMatrix.Of(1, 1, (_, _) => trace), LinearAlgebraShape.NUMBER, (_, _) => diagonal.Select(index => matrix[index, index]).Aggregate((sum, entry) => sum + entry));
    }

    /// <summary>
    /// Raises a matrix to a power.
    /// </summary>
    /// <remarks>
    /// It squares the matrix again and again, and each step is checked as a product of its own.
    /// </remarks>
    /// <param name="rows">The rows of the matrix, as many as it has columns.</param>
    /// <param name="exponent">The exponent, at least 0.</param>
    /// <returns>The power, which is the identity matrix for the exponent 0.</returns>
    /// <exception cref="MathComputationException">The matrix or the result is too large.</exception>
    public LinearAlgebraResult Power(IReadOnlyList<IReadOnlyList<Entity>> rows, int exponent)
    {
        var matrix = this.Read(rows, MATRIX_NAME);
        switch (exponent)
        {
            case 0:
                return this.ResultOf(ExactMatrix.Identity(matrix.RowCount), LinearAlgebraShape.MATRIX, (row, column) => row == column ? Entity.Number.Integer.One : Entity.Number.Integer.Zero);

            case 1:
                return this.ResultOf(matrix.Exact, LinearAlgebraShape.MATRIX, (row, column) => matrix[row, column]);
        }

        this.matrices.CheckPower(matrix.Exact, exponent);

        // From the second bit of the exponent on, each one squares the power, and multiplies it by the matrix when it is set:
        var steps = new List<MatrixProduct>();
        var power = matrix;
        for (var bit = int.Log2(exponent) - 1; bit >= 0; bit--)
        {
            power = this.MultiplyStep(power, power, steps);
            if ((exponent >> bit & 1) == 1)
                power = this.MultiplyStep(power, matrix, steps);
        }

        var draft = this.writer.Draft(power, LinearAlgebraShape.MATRIX, this.arithmetic.Reader.Divisors);
        return this.writer.WithDecimals(draft with { Verification = this.check.AreProducts(steps) }, power);
    }

    private MatrixOperand MultiplyStep(MatrixOperand left, MatrixOperand right, List<MatrixProduct> steps)
    {
        var product = this.writer.Write(this.matrices.Multiply(left.Exact, right.Exact));
        steps.Add(new(left, right, product));
        return product;
    }

    /// <summary>
    /// Writes and checks a result whose entries are defined one by one.
    /// </summary>
    private LinearAlgebraResult ResultOf(ExactMatrix value, LinearAlgebraShape shape, Func<int, int, Entity> definitionOf)
    {
        var result = this.writer.Write(value);
        var draft = this.writer.Draft(result, shape, this.arithmetic.Reader.Divisors);
        return this.writer.WithDecimals(draft with { Verification = this.check.IsDefinedBy(result, shape, definitionOf) }, result);
    }

    private MatrixOperand Read(IReadOnlyList<IReadOnlyList<Entity>> rows, string name)
    {
        var exact = ExactMatrix.Of(rows.Count, rows[0].Count, (row, column) => this.arithmetic.Reader.Read(rows[row][column]));
        this.CheckSize(exact, string.Create(CultureInfo.InvariantCulture, $"{name} has {rows.Count} rows and {rows[0].Count} columns"));
        return new([..rows.SelectMany(row => row)], exact);
    }

    private MatrixOperand ReadVector(IReadOnlyList<Entity> entries)
    {
        var exact = ExactMatrix.Of(entries.Count, 1, (row, _) => this.arithmetic.Reader.Read(entries[row]));
        this.CheckSize(exact, string.Create(CultureInfo.InvariantCulture, $"{VECTOR_NAME} has {entries.Count} entries"));
        return new(entries, exact);
    }

    /// <summary>
    /// Refuses a matrix which is too large for the kind of its entries.
    /// </summary>
    private void CheckSize(ExactMatrix matrix, string size)
    {
        var limit = MathLimits.MAX_NUMBER_MATRIX_SIZE;
        var reason = "when every entry is a fraction";
        if (matrix.Entries.Any(entry => this.arithmetic.DependsOnVariables(entry.Numerator) || this.arithmetic.DependsOnVariables(entry.Denominator)))
        {
            limit = MathLimits.MAX_VARIABLE_MATRIX_SIZE;
            reason = "when an entry has variables";
        }
        else if (matrix.Entries.Any(entry => entry.HasUnknowns || entry.Numerator.HasRoots || entry.Denominator.HasRoots))
        {
            limit = MathLimits.MAX_ROOT_MATRIX_SIZE;
            reason = "when an entry has a root, i, or a value such as pi";
        }

        if (Math.Max(matrix.RowCount, matrix.ColumnCount) > limit)
            throw new MathComputationException($"{size}, but the tool computes exactly with at most {limit} rows and columns {reason}.");
    }
}