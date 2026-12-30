using System.Text.Json.Nodes;

using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// What linear_algebra computed numerically, but did not store yet.
/// </summary>
/// <param name="operationName">The operation, as the model names it.</param>
/// <param name="question">What was computed, which every answer begins with.</param>
/// <param name="figures">What the result says besides its vectors and matrices, such as the rank.</param>
/// <param name="parts">The vectors and matrices of the result.</param>
/// <param name="origins">The stored results which this one was computed from. It holds only where they do, and counts as checked no further than they were.</param>
/// <param name="issues">What the model has to know about the result.</param>
internal sealed class NumericalAnswer(string operationName, JsonObject question, JsonObject figures, IReadOnlyList<NumericalPart> parts, IReadOnlyList<StoredResultOrigin> origins, IReadOnlyList<string> issues) : ILinearAlgebraAnswer
{
    private readonly string? condition = LinearAlgebraAnswer.CombineConditions([..origins.Select(origin => origin.Condition)]);

    private IEnumerable<NumericalPart> LongParts => parts.Where(part => part.IsLong);

    /// <inheritdoc />
    /// <remarks>
    /// The runtime checks each result with the numbers it computed, and returns none which fails. This proves nothing.
    /// </remarks>
    public SymbolicVerification Verification { get; } = origins.Aggregate(SymbolicVerification.PASSED, (verification, origin) => SymbolicResultCheck.Combined(verification, origin.Verification));

    /// <inheritdoc />
    public IEnumerable<NewCalculationResult> ToNewResults(string toolCallId) => this.LongParts.Select(part => part.ToNewResult(toolCallId, operationName, this.condition, this.Verification));

    /// <inheritdoc />
    public JsonObject ToJson(IReadOnlyList<CalculationResultReceipt> receipts, params ReadOnlySpan<string> furtherIssues)
    {
        List<string> allIssues = [..issues, ..LinearAlgebraAnswer.DescribeWeakOrigins(origins, SymbolicVerification.PASSED), ..furtherIssues];
        var receiptByPart = this.LongParts.Zip(receipts).ToDictionary(pair => pair.First, pair => pair.Second);

        var json = question.DeepClone().AsObject();
        json["approximate"] = true;
        foreach (var (name, figure) in figures)
            json[name] = figure?.DeepClone();

        foreach (var part in parts)
        {
            var receipt = receiptByPart.GetValueOrDefault(part);
            json[part.Name] = part.ToJson(receipt?.Result, allIssues);
            if (receipt is { Result: null })
                allIssues.Add($"'{part.Name}' was not stored, so no ID names it. {receipt.Reason.DescriptionForModel}");
        }

        if (this.condition is not null)
            json["condition"] = this.condition;

        json["verification"] = this.Verification.ResultName;
        if (allIssues.Count > 0)
            json["issues"] = new JsonArray([..allIssues.Select(issue => JsonValue.Create(issue))]);

        return json;
    }
}