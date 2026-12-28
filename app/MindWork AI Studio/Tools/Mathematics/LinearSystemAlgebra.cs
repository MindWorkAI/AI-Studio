using System.Globalization;

using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;
using AngouriMath.Core;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Solves systems of linear equations, and computes the rank of a matrix with all that follows from it: its echelon form and its null space.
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
/// <param name="workspace">Computes with the matrices, and writes and checks the results.</param>
public sealed class LinearSystemAlgebra(MatrixWorkspace workspace)
{
    /// <summary>
    /// The letters free parameters may have, the first one unless the entries use it. Neither r nor t is among them: the stored
    /// results of a chat are called r1, and tables t1.
    /// </summary>
    private const string PARAMETER_LETTERS = "pquvw";

    private static readonly Entity ZERO = Entity.Number.Integer.Zero;

    private readonly MatrixWorkspace workspace = workspace;

    /// <summary>
    /// Creates a workspace of its own for one call.
    /// </summary>
    /// <param name="domain">Whether the variables stand for real or for complex numbers. Complex ones are needed as soon as an entry is not real.</param>
    /// <param name="doubtfulValues">Counts the values of the call which take many digits.</param>
    /// <param name="issues">The issues of the result.</param>
    /// <param name="logger">Hears about proofs which contradict the values of the expressions.</param>
    /// <param name="token">The cancellation token of the computation.</param>
    public LinearSystemAlgebra(Domain domain, DoubtfulValues doubtfulValues, List<string> issues, ILogger logger, CancellationToken token) : this(new(domain, doubtfulValues, issues, logger, token))
    {
    }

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
        var basis = this.workspace.Writer.Write(this.workspace.Elimination.NullSpaceOf(this.workspace.Elimination.Divide(reduced, pivot, matrix.ColumnCount), reduced.PivotColumns));
        var result = this.workspace.ResultOf(basis, others.Length == 0 ? LinearAlgebraShape.NONE : LinearAlgebraShape.MATRIX, pivot, "the null space can be larger", () =>
            SymbolicResultCheck.Combined(this.IsRankNotSmaller(matrix, reduced), this.workspace.Check.HasProduct(matrix, basis, "The result", (_, _) => ZERO)));

        return result with { Dimension = others.Length };
    }

    /// <summary>
    /// Solves a system of linear equations.
    /// </summary>
    /// <remarks>
    /// An unknown without a pivot becomes a free parameter, so a single vector stands for all solutions. Only equations which
    /// contradict each other mean that there is none, and the check adds them up to 0 = 1.
    /// </remarks>
    /// <param name="rows">The coefficients of the unknowns, one row for each equation.</param>
    /// <param name="rightSide">The right side of the equations, one entry for each.</param>
    /// <returns>The solution, a vector with an entry for each unknown. Without a solution, there is no value.</returns>
    /// <exception cref="MathComputationException">The system or its solution is too large, or nothing decides whether a value is 0.</exception>
    public LinearAlgebraResult Solve(IReadOnlyList<IReadOnlyList<Entity>> rows, IReadOnlyList<Entity> rightSide) => this.Solve(this.workspace.Read(rows), this.workspace.ReadVector(rightSide), []);

    /// <summary>
    /// Solves a system of linear equations whose coefficients were read before.
    /// </summary>
    /// <param name="matrix">The coefficients of the unknowns, one row for each equation.</param>
    /// <param name="right">The right side of the equations, one row for each.</param>
    /// <param name="unknowns">The names of the unknowns, which no free parameter may get, or none when they have no names.</param>
    /// <returns>The solution, as above.</returns>
    /// <exception cref="MathComputationException">The solution is too large, or nothing decides whether a value is 0.</exception>
    public LinearAlgebraResult Solve(MatrixOperand matrix, MatrixOperand right, IReadOnlyList<Entity.Variable> unknowns)
    {
        var reduced = this.workspace.Elimination.Reduce(matrix.Exact.With(right.Exact), matrix.ColumnCount);
        if (this.ContradictionsOf(reduced, matrix.ColumnCount).Any())
            return this.WithoutSolution(matrix, right);

        var pivot = this.workspace.Writer.Simplify(reduced.Denominator);
        var others = ColumnsWithoutPivot(matrix, reduced);
        var parameters = ParametersFor(others.Length, [..matrix.Entries, ..right.Entries, ..unknowns]);
        var solution = this.workspace.Writer.Write(this.SolutionOf(this.workspace.Elimination.Divide(reduced, pivot, matrix.ColumnCount), reduced.PivotColumns, others, parameters));
        var result = this.workspace.ResultOf(solution, LinearAlgebraShape.VECTOR, pivot, "the system can have no solution, or further ones", () =>
            SymbolicResultCheck.Combined(this.IsRankNotSmaller(matrix, reduced), this.workspace.Check.HasProduct(matrix, solution, "The solution", (row, _) => right[row, 0])));

        return result with { Solutions = others.Length == 0 ? SolutionCount.ONE : SolutionCount.INFINITELY_MANY, FreeParameters = [..parameters.Select(parameter => parameter.Name)] };
    }

    /// <summary>
    /// The solution of a system: each unknown without a pivot is a parameter, and each other one follows from its row of the echelon form.
    /// </summary>
    private ExactMatrix SolutionOf(ExactMatrix echelon, IReadOnlyList<int> pivotColumns, int[] others, Entity.Variable[] parameters)
    {
        var arithmetic = this.workspace.Arithmetic;
        ExactFraction[] values = [..parameters.Select(arithmetic.Reader.Read)];
        var solution = new ExactFraction[pivotColumns.Count + others.Length];
        for (var index = 0; index < others.Length; index++)
            solution[others[index]] = values[index];

        for (var step = 0; step < pivotColumns.Count; step++)
        {
            var value = echelon[step, solution.Length];
            for (var index = 0; index < others.Length; index++)
                value = arithmetic.Fractions.Subtract(value, arithmetic.Fractions.Multiply(echelon[step, others[index]], values[index]));

            solution[pivotColumns[step]] = arithmetic.Cancellation.Cancel(value);
        }

        return ExactMatrix.Of(solution.Length, 1, (row, _) => solution[row]);
    }

    /// <summary>
    /// The parameters for the unknowns which may have any value, under names which the system does not use.
    /// </summary>
    /// <param name="count">How many are needed.</param>
    /// <param name="entries">Everything the system consists of, its unknowns included.</param>
    /// <returns>The parameters, such as p_1 and p_2.</returns>
    /// <exception cref="MathComputationException">The system uses the names for all of the letters.</exception>
    public static Entity.Variable[] ParametersFor(int count, IEnumerable<Entity> entries)
    {
        if (count == 0)
            return [];

        HashSet<string> used = [..entries.SelectMany(MathVariables.FreeIn).Select(variable => variable.Name)];
        var letter = PARAMETER_LETTERS.Cast<char?>().FirstOrDefault(letter => !Enumerable.Range(1, count).Any(number => used.Contains(NameOf(letter!.Value, number))))
            ?? throw new MathComputationException($"The system has infinitely many solutions, but the tool finds no names for their free parameters, since the system uses variables such as {NameOf(PARAMETER_LETTERS[0], 1)} for each of the letters {string.Join(", ", PARAMETER_LETTERS.ToCharArray())}.");

        return [..Enumerable.Range(1, count).Select(number => MathS.Var(NameOf(letter, number)))];
    }

    private static string NameOf(char letter, int number) => string.Create(CultureInfo.InvariantCulture, $"{letter}_{number}");

    /// <summary>
    /// The rows of a reduced system which say that 0 equals something else. Those with the simplest contradiction come first.
    /// </summary>
    private IEnumerable<IReadOnlyList<ExactPolynomial>> ContradictionsOf(ReducedMatrix reduced, int unknownCount) => reduced.Numerators
        .Skip(reduced.Rank)
        .Where(row => !row[unknownCount].IsZero)
        .OrderBy(row => this.workspace.Arithmetic.DependsOnVariables(row[unknownCount]))
        .ThenBy(row => row[unknownCount].HasUnknowns)
        .ThenBy(row => row[unknownCount].Terms.Count)
        .Where(row => !this.workspace.Arithmetic.ZeroTest.IsZero(row[unknownCount]));

    /// <summary>
    /// The result for a system whose equations contradict each other.
    /// </summary>
    /// <remarks>
    /// The identity matrix takes part in the elimination, so that each row tells which sum of the equations it is.
    /// </remarks>
    private LinearAlgebraResult WithoutSolution(MatrixOperand matrix, MatrixOperand right)
    {
        var fractions = this.workspace.Arithmetic.Fractions;
        var unknownCount = matrix.ColumnCount;
        var reduced = this.workspace.Elimination.Reduce(matrix.Exact.With(right.Exact).With(ExactMatrix.Identity(matrix.RowCount)), unknownCount);
        var contradiction = this.ContradictionsOf(reduced, unknownCount).First();
        var divisor = ExactFraction.Of(contradiction[unknownCount]);
        var weights = ExactMatrix.Of(1, matrix.RowCount, (_, equation) => this.workspace.Arithmetic.Cancellation.Cancel(fractions.Divide(ExactFraction.Of(contradiction[unknownCount + 1 + equation]), divisor)));
        var result = this.workspace.ResultOf(new([], ExactMatrix.Of(0, 1, (_, _) => ExactFraction.ZERO)), LinearAlgebraShape.NONE, ExactFraction.Of(fractions.CommonDenominatorOf(weights.Entries)), "the system can have solutions", () =>
            this.workspace.Check.IsContradiction(matrix, right, this.workspace.Writer.Write(weights)));

        return result with { Solutions = SolutionCount.NONE };
    }

    private SymbolicVerification IsRankNotSmaller(MatrixOperand matrix, ReducedMatrix reduced) => this.workspace.Determinants.IsOtherThanZero(matrix.Part(reduced.PivotRows, reduced.PivotColumns));

    private static int[] ColumnsWithoutPivot(MatrixOperand matrix, ReducedMatrix reduced) => [..Enumerable.Range(0, matrix.ColumnCount).Except(reduced.PivotColumns)];

    private static int[] AllRows(MatrixOperand matrix) => [..Enumerable.Range(0, matrix.RowCount)];
}