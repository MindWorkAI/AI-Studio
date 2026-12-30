using System.Text.Json.Nodes;

using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics.NumericalMatrices;
using AIStudio.Tools.Rust;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// Turns the numbers which the runtime computed into what the model gets to know.
/// </summary>
/// <param name="request">What was computed.</param>
internal sealed class NumericalAnswerWriter(LinearAlgebraRequest request)
{
    /// <summary>
    /// The share of an eigenvector or a singular vector which may be uncertain. Beyond it, even the first digit of its largest entry can be wrong.
    /// </summary>
    private const double MAX_VECTOR_ERROR = 0.1;

    private const string SOLUTIONS = "solutions";

    private const string RANK = "rank";

    /// <summary>
    /// Writes eigenvalues, and their eigenvectors when there are any.
    /// </summary>
    /// <param name="found">What the runtime found.</param>
    public NumericalAnswer Write(NumericalEigenvalues found)
    {
        found = found with { VectorErrors = WithoutUncertain(found.VectorErrors) };
        var values = NumericalPart.OfVector("eigenvalues", found.Real, found.Imaginary, found.Errors);
        NumericalPart[] parts = found.Vectors is null ? [values] : [values, NumericalPart.OfColumns("eigenvectors", found.Vectors, found.VectorErrors)];
        return this.AnswerOf([], parts, NumericalIssues.OfEigenvalues(found, values));
    }

    /// <summary>
    /// Writes a singular value decomposition, or only the condition number when there are no singular vectors.
    /// </summary>
    /// <param name="found">What the runtime found.</param>
    public NumericalAnswer Write(NumericalSingularValues found)
    {
        if (found is not { Left: { } left, Right: { } right })
            return this.WriteCondition(found);

        found = found with { VectorErrors = WithoutUncertain(found.VectorErrors) };
        var values = NumericalPart.OfVector("singular_values", found.Values, null, [..found.Values.Select(_ => (double?)found.Error)]);
        NumericalPart[] parts = [values, NumericalPart.OfColumns("left_singular_vectors", left, found.VectorErrors), NumericalPart.OfColumns("right_singular_vectors", right, found.VectorErrors)];
        return this.AnswerOf(new() { [RANK] = found.Rank }, parts, NumericalIssues.OfSingularValues(found, values));
    }

    /// <summary>
    /// Writes the solution of a least squares problem.
    /// </summary>
    /// <param name="found">What the runtime found.</param>
    public NumericalAnswer Write(NumericalLeastSquares found)
    {
        if (found.Solution is not { } solution)
        {
            var columnCount = request.Matrix!.ColumnCount;
            return this.AnswerOf(new() { [SOLUTIONS] = "infinitely_many", [RANK] = found.Rank }, [], [$"As far as floating-point numbers can tell, the matrix has the rank {found.Rank}, but {columnCount} columns. So infinitely many solutions come equally close, and there are no unknowns."]);
        }

        var unknowns = NumericalPart.OfVector("unknowns", solution.Values, null, [..solution.Errors.Select(error => (double?)error)]);
        var figures = new JsonObject
        {
            [SOLUTIONS] = "one",
            ["residual"] = FigureOf(solution.Residual, solution.ResidualError),
        };

        return this.AnswerOf(figures, [unknowns], NumericalIssues.OfZeros(unknowns, "unknown"));
    }

    private NumericalAnswer WriteCondition(NumericalSingularValues found)
    {
        const string CONDITION_NUMBER = "condition_number";
        var figures = new JsonObject();
        List<string> issues = [];
        if (found.Condition is not { } condition)
            issues.Add("Every entry of the matrix is 0, or cannot be told from 0. Such a matrix has no condition number.");
        else if (condition.Error is { } error && NumericalDecimals.CountCertainDigits(condition.Value, error) > 0)
            figures[CONDITION_NUMBER] = FigureOf(condition.Value, error);
        else
        {
            var bound = NumericalDecimals.FormatLowerBound((found.Values[0] - found.Error) / (found.Values[^1] + found.Error));
            figures[CONDITION_NUMBER] = new JsonObject { ["at_least"] = bound };
            issues.Add($"The smallest singular value is 0, or so small that no digit of it is certain. So the condition number is at least {bound}, and infinite when the matrix is singular.");
        }

        figures[RANK] = found.Rank;
        return this.AnswerOf(figures, [], [..issues, ..NumericalIssues.OfRank(found)]);
    }

    private static double?[] WithoutUncertain(IReadOnlyList<double?> vectorErrors) => [..vectorErrors.Select(error => error is <= MAX_VECTOR_ERROR ? error : null)];

    /// <summary>
    /// Writes a single number with its certain digits and how far it may be off.
    /// </summary>
    private static JsonObject FigureOf(double value, double error) => new()
    {
        ["decimal"] = NumericalDecimals.Format(value, 0, error, NumericalDecimals.DIGITS),
        ["error"] = NumericalDecimals.FormatError(NumericalDecimals.ErrorOfDecimal(value, error)),
    };

    private NumericalAnswer AnswerOf(JsonObject figures, IReadOnlyList<NumericalPart> parts, IEnumerable<string> issues)
    {
        StoredResultOrigin[] origins = [..request.Origins];
        var unknownErrors = origins.Where(origin => origin.HasUnknownError).Select(origin => $"It is not known how far the decimals of the stored result {origin.ResultId} may be off, so each error here counts only how they were rounded.");
        return new(LinearAlgebraArguments.NameOf(request.Operation), this.DescribeQuestion(), figures, parts, origins, [..issues, ..unknownErrors]);
    }

    /// <summary>
    /// Says what was computed. The entries are not repeated, but the size shows the model whether every row arrived.
    /// </summary>
    private JsonObject DescribeQuestion()
    {
        var matrix = request.Matrix!;
        var question = new JsonObject { ["operation"] = LinearAlgebraArguments.NameOf(request.Operation) };
        if (matrix.Stored is { } stored)
            question[LinearAlgebraArguments.MATRIX] = stored.Id;

        question["row_count"] = matrix.RowCount;
        question["column_count"] = matrix.ColumnCount;
        if (request.Vectors is [{ Stored: { } storedVector }])
            question[LinearAlgebraArguments.VECTORS] = new JsonArray(JsonValue.Create(storedVector.Id));

        return question;
    }
}