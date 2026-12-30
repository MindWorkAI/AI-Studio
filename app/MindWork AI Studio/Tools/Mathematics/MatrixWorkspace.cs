using System.Globalization;

using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;
using AngouriMath.Core;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// What every operation with matrices needs: reading the entries, and turning what was computed into a checked result.
/// </summary>
/// <remarks>
/// Make one for each call of a tool, since the limits of its parts hold for the whole call, and call it inside a computation of
/// MathComputationService.
/// </remarks>
public sealed class MatrixWorkspace
{
    private const string MATRIX_NAME = "The matrix";

    private const string SECOND_MATRIX_NAME = "The second matrix";

    private const string VECTOR_NAME = "The vector";

    private readonly List<string> issues;

    /// <summary>
    /// Creates the workspace for one call.
    /// </summary>
    /// <param name="domain">Whether the variables stand for real or for complex numbers. Complex ones are needed as soon as an entry is not real.</param>
    /// <param name="doubtfulValues">Counts the values of the call which take many digits.</param>
    /// <param name="issues">The issues of the result.</param>
    /// <param name="logger">Hears about proofs which contradict the values of the expressions.</param>
    /// <param name="token">The cancellation token of the computation.</param>
    public MatrixWorkspace(Domain domain, DoubtfulValues doubtfulValues, List<string> issues, ILogger logger, CancellationToken token)
    {
        var check = new SymbolicResultCheck(domain, issues, logger);
        this.ResultCheck = check;
        this.issues = issues;
        this.Arithmetic = new(domain, doubtfulValues, logger, token);
        this.Roots = new(this.Arithmetic, token);
        this.Matrices = new(this.Arithmetic);
        this.Elimination = new(this.Arithmetic);
        this.Writer = new(this.Arithmetic, doubtfulValues, issues, token);
        this.Check = new(check, issues, token);
        this.Determinants = new(check, issues, token);
        this.Eigenvalues = new(check, this.Determinants, token);
        this.Eigenvectors = new(check, this.Determinants, token);
    }

    /// <summary>
    /// Computes with single entries.
    /// </summary>
    public ExactArithmetic Arithmetic { get; }

    /// <summary>
    /// Finds the decimals of the roots of polynomials.
    /// </summary>
    public PolynomialRootFinder Roots { get; }

    /// <summary>
    /// Adds and multiplies whole matrices.
    /// </summary>
    public MatrixArithmetic Matrices { get; }

    /// <summary>
    /// Finds pivots, and everything which follows from them.
    /// </summary>
    public MatrixElimination Elimination { get; }

    /// <summary>
    /// Writes results.
    /// </summary>
    public MatrixResultWriter Writer { get; }

    /// <summary>
    /// Checks single expressions. All other checks of the workspace share its limits.
    /// </summary>
    public SymbolicResultCheck ResultCheck { get; }

    /// <summary>
    /// Checks results entry by entry.
    /// </summary>
    public MatrixCheck Check { get; }

    /// <summary>
    /// Checks determinants.
    /// </summary>
    public DeterminantCheck Determinants { get; }

    /// <summary>
    /// Checks eigenvalues.
    /// </summary>
    public EigenvalueCheck Eigenvalues { get; }

    /// <summary>
    /// Checks eigenvectors.
    /// </summary>
    public EigenvectorCheck Eigenvectors { get; }

    /// <summary>
    /// Reads the matrix of a call.
    /// </summary>
    /// <param name="rows">Its rows.</param>
    /// <returns>The matrix.</returns>
    /// <exception cref="MathComputationException">The matrix is too large, or nothing can be computed exactly with an entry.</exception>
    public MatrixOperand Read(IReadOnlyList<IReadOnlyList<Entity>> rows) => this.Read(rows, MATRIX_NAME);

    /// <summary>
    /// Reads the second matrix of a call.
    /// </summary>
    /// <param name="rows">Its rows.</param>
    /// <returns>The matrix.</returns>
    /// <exception cref="MathComputationException">The matrix is too large, or nothing can be computed exactly with an entry.</exception>
    public MatrixOperand ReadSecond(IReadOnlyList<IReadOnlyList<Entity>> rows) => this.Read(rows, SECOND_MATRIX_NAME);

    /// <summary>
    /// Reads the vector of a call as a matrix with a single column.
    /// </summary>
    /// <param name="entries">Its entries.</param>
    /// <returns>The matrix.</returns>
    /// <exception cref="MathComputationException">The vector is too long, or nothing can be computed exactly with an entry.</exception>
    public MatrixOperand ReadVector(IReadOnlyList<Entity> entries)
    {
        var exact = ExactMatrix.Of(entries.Count, 1, (row, _) => this.Arithmetic.Reader.Read(entries[row]));
        this.CheckSize(exact, string.Create(CultureInfo.InvariantCulture, $"{VECTOR_NAME} has {entries.Count} entries"));
        return new(entries, exact);
    }

    /// <summary>
    /// Writes and checks a result which holds wherever the entries of the call have a value.
    /// </summary>
    /// <param name="result">The result. A number is a matrix with a single entry, and a vector one with a single column.</param>
    /// <param name="shape">What the result is.</param>
    /// <param name="check">Checks the result. It runs once the result is known to be short enough.</param>
    /// <returns>The result with its condition and its decimals.</returns>
    /// <exception cref="MathComputationException">The result is too long.</exception>
    public LinearAlgebraResult ResultOf(MatrixOperand result, LinearAlgebraShape shape, Func<SymbolicVerification> check)
    {
        var draft = this.Writer.Draft(result, shape, this.Arithmetic.Reader.Divisors);
        return this.Writer.WithDecimals(draft with { Verification = check() }, result);
    }

    /// <summary>
    /// Writes and checks a result which holds only where a value is not 0.
    /// </summary>
    /// <param name="result">The result. A number is a matrix with a single entry, and a vector one with a single column.</param>
    /// <param name="shape">What the result is.</param>
    /// <param name="pivot">The value.</param>
    /// <param name="exception">What may hold where the value is 0, e.g., the rank can be smaller.</param>
    /// <param name="check">Checks the result. It runs once the result is known to be short enough.</param>
    /// <returns>The result with its condition and its decimals.</returns>
    /// <exception cref="MathComputationException">The result is too long.</exception>
    public LinearAlgebraResult ResultOf(MatrixOperand result, LinearAlgebraShape shape, ExactFraction pivot, string exception, Func<SymbolicVerification> check)
    {
        var draft = this.Writer.Draft(result, shape, [..this.Arithmetic.Reader.Divisors, pivot.Numerator]);
        if (this.Arithmetic.DependsOnVariables(pivot.Numerator))
            this.issues.Add($"For values which violate the condition, {exception}.");

        return this.Writer.WithDecimals(draft with { Verification = check() }, result);
    }

    /// <summary>
    /// Takes the coefficients or the constants of equations as a matrix, and refuses one which is too large.
    /// </summary>
    /// <param name="exact">The matrix.</param>
    /// <param name="size">How large the system is, as a refusal says it, e.g., The system has 3 equations and 2 unknowns.</param>
    /// <returns>The matrix in both of its forms.</returns>
    /// <exception cref="MathComputationException">The matrix is too large for the kind of its entries.</exception>
    public MatrixOperand Take(ExactMatrix exact, string size)
    {
        this.CheckSize(exact, size, "equations and unknowns", "a coefficient");
        return new([..exact.Entries.Select(this.Arithmetic.Writer.Write)], exact);
    }

    /// <summary>
    /// Says what the entries of a matrix are, however large it is.
    /// </summary>
    /// <param name="rows">Its rows.</param>
    /// <returns>The kind of its entries, as far as they can be read exactly.</returns>
    /// <exception cref="MathComputationException">Nothing can be computed exactly with an entry.</exception>
    public MatrixEntryKind KindOf(IReadOnlyList<IReadOnlyList<Entity>> rows) => this.KindOf(this.ReadExactly(rows));

    private MatrixEntryKind KindOf(ExactMatrix matrix)
    {
        if (matrix.Entries.Any(entry => this.Arithmetic.DependsOnVariables(entry.Numerator) || this.Arithmetic.DependsOnVariables(entry.Denominator)))
            return MatrixEntryKind.VARIABLES;

        return matrix.Entries.Any(entry => entry.HasUnknowns || entry.Numerator.HasRoots || entry.Denominator.HasRoots) ? MatrixEntryKind.ROOTS : MatrixEntryKind.FRACTIONS;
    }

    private ExactMatrix ReadExactly(IReadOnlyList<IReadOnlyList<Entity>> rows) => ExactMatrix.Of(rows.Count, rows[0].Count, (row, column) => this.Arithmetic.Reader.Read(rows[row][column]));

    private MatrixOperand Read(IReadOnlyList<IReadOnlyList<Entity>> rows, string name)
    {
        var exact = this.ReadExactly(rows);
        this.CheckSize(exact, string.Create(CultureInfo.InvariantCulture, $"{name} has {rows.Count} rows and {rows[0].Count} columns"));
        return new([..rows.SelectMany(row => row)], exact);
    }

    /// <summary>
    /// Refuses a matrix which is too large for the kind of its entries.
    /// </summary>
    private void CheckSize(ExactMatrix matrix, string size, string units = "rows and columns", string part = "an entry")
    {
        var (limit, reason) = this.KindOf(matrix) switch
        {
            MatrixEntryKind.VARIABLES => (MathLimits.MAX_VARIABLE_MATRIX_SIZE, $"when {part} has variables"),
            MatrixEntryKind.ROOTS => (MathLimits.MAX_ROOT_MATRIX_SIZE, $"when {part} has a root, i, or a value such as pi"),
            _ => (MathLimits.MAX_NUMBER_MATRIX_SIZE, "when every entry is a fraction"),
        };

        if (Math.Max(matrix.RowCount, matrix.ColumnCount) > limit)
            throw new MathComputationException($"{size}, but the tool computes exactly with at most {limit} {units} {reason}.");
    }
}