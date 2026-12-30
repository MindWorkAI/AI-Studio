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

    private readonly string? condition = CombineConditions([..origins.Select(origin => origin.Condition), result.Condition is null ? null : MathFormatting.ToText(result.Condition, CONDITION_NAME)]);

    private readonly string? exactDegrees = result.ExactDegrees is null ? null : MathFormatting.ToText(result.ExactDegrees, "The angle in degrees");

    private readonly string[] storedEntries = IsLong(result) || result.Text is null ? [..result.Entries.Select((entry, index) => MathFormatting.ToText(entry, MatrixResultWriter.NameOf(result.Shape, result.ColumnCount, index)))] : [];

    private readonly EigenvalueAnswer? eigenvalues = result.Eigenvalues is null ? null : new(result.Eigenvalues, result.Digits);

    /// <summary>
    /// Whether the exact form of the result is what the model reads at best: rounding whole numbers loses digits and saves little, and there may be no decimals to round.
    /// </summary>
    private readonly bool isBestShownExactly = result.Text is not null && (result.Decimals.Count == 0 || result.Entries.All(entry => entry is Entity.Number.Integer));

    private IReadOnlyList<StorablePart>? parts;

    /// <summary>
    /// What is too long to be copied into the next call, so that it belongs into files; empty for a short result.
    /// </summary>
    public IReadOnlyList<StorablePart> Parts => this.parts ??= this.storedEntries.Length > 0
        ? [new(RESULT_NAME, "The result was not stored, so no ID names it.", result.Shape is LinearAlgebraShape.MATRIX ? CalculationResultKind.MATRIX : CalculationResultKind.VECTOR, this.storedEntries, result.ColumnCount, result.Decimals, result.Digits, this.condition)]
        : this.eigenvalues?.CreateParts(this.condition) ?? [];

    /// <summary>
    /// How far the result was checked, together with the stored results it was computed from.
    /// </summary>
    public SymbolicVerification Verification { get; } = origins.Aggregate(result.Verification, (verification, origin) => SymbolicResultCheck.Combined(verification, origin.Verification));

    /// <summary>
    /// The parts of the result for the store.
    /// </summary>
    /// <param name="toolCallId">The ID of the call.</param>
    /// <returns>The parts in their order, with their exact entries and decimals.</returns>
    public IEnumerable<NewCalculationResult> ToNewResults(string toolCallId) => this.Parts.Select(part =>
        new NewCalculationResult(toolCallId, ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID, operationName, part.Name, part.Kind, part.Entries.Count / part.ColumnCount, part.ColumnCount, part.Decimals.Count > 0 ? part.Digits : null, part.Condition, this.Verification, part.Rows));

    /// <summary>
    /// The answer for the model.
    /// </summary>
    /// <param name="receipts">What came of storing each of the Parts; empty when nobody stored any. The model then needs all digits.</param>
    /// <param name="furtherIssues">What the model has to know in addition.</param>
    /// <returns>The answer as JSON.</returns>
    /// <exception cref="MathComputationException">Nobody stored the result, and it is too long to be returned.</exception>
    public JsonObject ToJson(IReadOnlyList<CalculationResultReceipt> receipts, params ReadOnlySpan<string> furtherIssues)
    {
        var hasDecimals = result.Decimals.Count > 0;
        var storedResult = this.storedEntries.Length > 0 ? receipts.FirstOrDefault()?.Result : null;
        if (this.storedEntries.Length > 0 && storedResult is null && result.Text is null && !hasDecimals)
            throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"The exact result has more than {MathLimits.MAX_RESULT_LENGTH:N0} characters. The tool returns such a result only as a stored one, and this one was not stored."));

        var json = question.DeepClone().AsObject();
        if (result.Solutions is not null)
            json["solutions"] = NameOf(result.Solutions.Value);

        if (result.Dimension is not null)
            json["dimension"] = result.Dimension;

        if (storedResult is not null)
            json["stored_result"] = storedResult.Id;

        List<string> allIssues = [..issues, ..this.DescribeWeakOrigins(), ..furtherIssues, ..this.Parts.Zip(receipts).Where(pair => pair.Second.Result is null).Select(pair => $"{pair.First.NotStoredIssue} {pair.Second.Reason.DescriptionForModel}")];
        var isRounded = storedResult is not null && IsLong(result) && hasDecimals && !this.isBestShownExactly;
        if (!isRounded && result.Shape is not LinearAlgebraShape.NONE)
        {
            AddOrName(json, RESULT_NAME, result.Text, allIssues);
            AddOrName(json, LATEX_NAME, result.Latex, allIssues);
        }

        allIssues.AddRange(this.Parts.Zip(receipts)
            .Where(pair => pair.Second.Result is not null && pair.First.Entries.Any(entry => entry.Length > MathLimits.MAX_EXPRESSION_LENGTH))
            .Select(pair => string.Create(CultureInfo.InvariantCulture, $"The stored result {pair.Second.Result!.Id} has entries of more than {MathLimits.MAX_EXPRESSION_LENGTH:N0} characters, so it can be read, but no tool can compute with it.")));

        var hasDecimalsOfEigenvalues = this.eigenvalues?.AddTo(json, receipts, allIssues) is true;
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

        if (hasDecimalsOfEigenvalues)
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

    /// <summary>
    /// The condition under which all of the given ones are met, or null when there is none.
    /// </summary>
    /// <param name="conditions">The conditions; null stands for none.</param>
    /// <returns>The condition in the syntax of the tools.</returns>
    /// <exception cref="MathComputationException">The condition is too long.</exception>
    public static string? CombineConditions(IReadOnlyList<string?> conditions)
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