using System.Globalization;
using System.Text.Json.Nodes;

using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;

using AngouriMath;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// What linear_algebra computed, already written as text, but not yet stored.
/// </summary>
/// <remarks>
/// Expressions become texts only within MathComputationService, and a result is stored outside of it, since that waits for
/// the disk. What the model reads depends on whether the result could be stored, so its JSON comes last.
/// </remarks>
/// <param name="operationName">The operation, as the model names it.</param>
/// <param name="question">The computation as the tool read it, which every answer begins with.</param>
/// <param name="result">The result.</param>
/// <param name="origins">The stored results which this one was computed from. It holds only where they do, and counts as checked no further than they were.</param>
/// <param name="issues">What the model has to know about the result.</param>
internal sealed class LinearAlgebraAnswer(string operationName, JsonObject question, LinearAlgebraResult result, IReadOnlyList<StoredResultOrigin> origins, IReadOnlyList<string> issues)
{
    private const string CONDITION_NAME = "The condition of the result";

    private const string RESULT_NAME = "result";

    private const string LATEX_NAME = "result_latex";

    private readonly string? condition = Combine([..origins.Select(origin => origin.Condition), result.Condition is null ? null : MathFormatting.ToText(result.Condition, CONDITION_NAME)]);

    private readonly string? exactDegrees = result.ExactDegrees is null ? null : MathFormatting.ToText(result.ExactDegrees, "The angle in degrees");

    private readonly string[] storedEntries = IsLong(result) || result.Text is null ? [..result.Entries.Select((entry, index) => MathFormatting.ToText(entry, MatrixResultWriter.NameOf(result.Shape, result.ColumnCount, index)))] : [];

    /// <summary>
    /// Whether the exact form of the result is what the model reads at best: rounding whole numbers loses digits and saves little, and there may be no decimals to round.
    /// </summary>
    private readonly bool isBestShownExactly = result.Text is not null && (result.Decimals.Count == 0 || result.Entries.All(entry => entry is Entity.Number.Integer));

    /// <summary>
    /// Whether the result is too long to be copied into the next call, so that it belongs into a file.
    /// </summary>
    public bool IsWorthStoring => this.storedEntries.Length > 0;

    /// <summary>
    /// How far the result was checked, together with the stored results it was computed from.
    /// </summary>
    public SymbolicVerification Verification { get; } = origins.Aggregate(result.Verification, (verification, origin) => SymbolicResultCheck.Combined(verification, origin.Verification));

    /// <summary>
    /// The result for the store.
    /// </summary>
    /// <param name="toolCallId">The ID of the call.</param>
    /// <returns>The result with its exact entries and their decimals.</returns>
    public NewCalculationResult ToNewResult(string toolCallId)
    {
        var hasDecimals = result.Decimals.Count > 0;
        var columnCount = result.ColumnCount;
        var rows = this.storedEntries.Chunk(columnCount).Select((entries, row) => new CalculationResultRow
        {
            Exact = [..entries],
            Decimals = hasDecimals ? [..result.Decimals.Skip(row * columnCount).Take(columnCount)] : null,
        });

        return new(toolCallId, ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID, operationName, "result", result.Shape is LinearAlgebraShape.MATRIX ? CalculationResultKind.MATRIX : CalculationResultKind.VECTOR, this.storedEntries.Length / columnCount, columnCount, hasDecimals ? result.Digits : null, this.condition, this.Verification, rows);
    }

    /// <summary>
    /// The answer for the model.
    /// </summary>
    /// <param name="stored">The reference of the stored result, or null when nobody stored it. The model then needs all digits.</param>
    /// <param name="furtherIssues">What the model has to know in addition.</param>
    /// <returns>The answer as JSON.</returns>
    /// <exception cref="MathComputationException">Nobody stored the result, and it is too long to be returned.</exception>
    public JsonObject ToJson(StoredCalculationResult? stored = null, params ReadOnlySpan<string> furtherIssues)
    {
        var hasDecimals = result.Decimals.Count > 0;
        if (this.IsWorthStoring && stored is null && result.Text is null && !hasDecimals)
            throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"The exact result has more than {MathLimits.MAX_RESULT_LENGTH:N0} characters. The tool returns such a result only as a stored one, and this one was not stored."));

        var json = question.DeepClone().AsObject();
        if (result.Solutions is not null)
            json["solutions"] = NameOf(result.Solutions.Value);

        if (result.Dimension is not null)
            json["dimension"] = result.Dimension;

        if (stored is not null)
            json["stored_result"] = stored.Id;

        List<string> allIssues = [..issues, ..this.DescribeWeakOrigins(), ..furtherIssues];
        var isRounded = stored is not null && IsLong(result) && hasDecimals && !this.isBestShownExactly;
        if (!isRounded && result.Shape is not LinearAlgebraShape.NONE)
        {
            AddOrName(json, RESULT_NAME, result.Text, allIssues);
            AddOrName(json, LATEX_NAME, result.Latex, allIssues);
        }

        if (stored is not null && this.storedEntries.Any(entry => entry.Length > MathLimits.MAX_EXPRESSION_LENGTH))
            allIssues.Add(string.Create(CultureInfo.InvariantCulture, $"The stored result {stored.Id} has entries of more than {MathLimits.MAX_EXPRESSION_LENGTH:N0} characters, so it can be read, but no tool can compute with it."));

        if (result.Eigenvalues is not null)
            json["eigenvalues"] = new JsonArray([..result.Eigenvalues.Select(Describe)]);

        if (result.PolynomialVariable is not null)
            json["polynomial_variable"] = result.PolynomialVariable;

        if (result.FreeParameters is { Count: > 0 } freeParameters)
            json["free_parameters"] = ArrayOf(freeParameters);

        if (result.PivotColumns is not null)
            json["pivot_columns"] = new JsonArray([..result.PivotColumns.Select(column => JsonValue.Create(column))]);

        if (this.condition is not null)
            json["condition"] = this.condition;

        // The decimals of whole numbers say nothing new, and a matrix has many of them:
        if (hasDecimals && !(result.Shape is LinearAlgebraShape.MATRIX && this.isBestShownExactly))
        {
            var decimals = isRounded ? result.RoundedDecimals : result.Decimals;
            if (result.Shape is LinearAlgebraShape.NUMBER)
                json["decimal"] = decimals[0];
            else
                json["decimals"] = result.Shape is LinearAlgebraShape.MATRIX ? new JsonArray([..decimals.Chunk(result.ColumnCount).Select(ArrayOf)]) : ArrayOf(decimals);

            json["digits"] = isRounded ? Math.Min(result.Digits, MathLimits.ROUNDED_DIGITS) : result.Digits;
        }

        if (result.Eigenvalues?.Any(eigenvalue => eigenvalue.Decimals.Count > 0 || eigenvalue.Vectors?.Any(vector => vector.Decimals.Count > 0) is true) is true)
            json["digits"] = result.Digits;

        if (result.IsDiagonalizable is not null)
            json["diagonalizable"] = result.IsDiagonalizable;

        if (result.IsComplete is not null)
            json["complete"] = result.IsComplete;

        if (result.Degrees is not null)
            json["degrees"] = result.Degrees;

        if (this.exactDegrees is not null)
            json["degrees_exact"] = this.exactDegrees;

        json["verification"] = this.Verification.ResultName;
        if (allIssues.Count > 0)
            json["issues"] = ArrayOf(allIssues);

        return json;
    }

    private static bool IsLong(LinearAlgebraResult result) => result.Entries.Count > MathLimits.MAX_ENTRIES_SHOWN_IN_FULL;

    private static string NameOf(SolutionCount count) => count switch
    {
        SolutionCount.NONE => "none",
        SolutionCount.ONE => "one",
        _ => "infinitely_many",
    };

    private static JsonObject Describe(Eigenvalue eigenvalue)
    {
        var json = new JsonObject { [eigenvalue.IsRootOf ? "root_of" : "value"] = eigenvalue.Text };
        if (eigenvalue.Latex != eigenvalue.Text)
            json[eigenvalue.IsRootOf ? "root_of_latex" : "latex"] = eigenvalue.Latex;

        if (eigenvalue.Decimals.Count > 0)
            json[eigenvalue.IsRootOf ? "decimals" : "decimal"] = eigenvalue.IsRootOf ? ArrayOf(eigenvalue.Decimals) : eigenvalue.Decimals[0];

        json["multiplicity"] = eigenvalue.Multiplicity;
        if (eigenvalue.Vectors is not { } vectors)
            return json;

        json["eigenvectors"] = new JsonArray([..vectors.Select(vector => ArrayOf(vector.Entries))]);
        if (vectors.Any(vector => vector.Decimals.Count > 0))
            json["eigenvector_decimals"] = new JsonArray([..vectors.Select(vector => eigenvalue.IsRootOf ? new JsonArray([..vector.Decimals.Select(ArrayOf)]) : ArrayOf(vector.Decimals.FirstOrDefault(vector.Entries)))]);

        return json;
    }

    private static JsonArray ArrayOf(IEnumerable<string> texts) => new([..texts.Select(text => JsonValue.Create(text))]);

    /// <summary>
    /// Adds one form of the result, or says that it is missing.
    /// </summary>
    private static void AddOrName(JsonObject json, string name, string? text, List<string> issues)
    {
        if (text is not null)
            json[name] = text;
        else
            issues.Add(string.Create(CultureInfo.InvariantCulture, $"'{name}' is left out, since it has more than {MathLimits.MAX_RESULT_LENGTH:N0} characters."));
    }

    /// <summary>
    /// Names the stored results which were checked less far than this calculation, since the model would wonder about its verification otherwise.
    /// </summary>
    private IEnumerable<string> DescribeWeakOrigins() => origins
        .Where(origin => SymbolicResultCheck.Combined(result.Verification, origin.Verification) != result.Verification)
        .Select(origin => origin.Verification switch
        {
            SymbolicVerification.PASSED => $"The stored result {origin.ResultId} was checked only numerically, so nothing computed from it counts as proved.",
            SymbolicVerification.FAILED => $"The stored result {origin.ResultId} failed its check, so nothing computed from it is reliable.",
            _ => $"The stored result {origin.ResultId} was not checked, so nothing computed from it counts as checked.",
        });

    private static string? Combine(IReadOnlyList<string?> conditions)
    {
        string[] different = [..conditions.OfType<string>().Distinct(StringComparer.Ordinal)];
        return different.Length switch
        {
            0 => null,
            1 => different[0],
            _ => MathFormatting.EnsureLength(string.Join(" and ", different.Select(condition => $"({condition})")), CONDITION_NAME),
        };
    }
}