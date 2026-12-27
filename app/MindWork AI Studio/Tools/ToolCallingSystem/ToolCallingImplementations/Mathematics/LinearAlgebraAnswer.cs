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
/// <param name="givenConditions">Where the vectors hold which the result was computed from, since it holds nowhere else either.</param>
/// <param name="issues">What the model has to know about the result.</param>
internal sealed class LinearAlgebraAnswer(string operationName, JsonObject question, VectorResult result, IReadOnlyList<string> givenConditions, IReadOnlyList<string> issues)
{
    private const string CONDITION_NAME = "The condition of the result";

    private readonly string? condition = Combine(result.Condition is null ? givenConditions : [..givenConditions, MathFormatting.ToText(result.Condition, CONDITION_NAME)]);

    private readonly string? exactDegrees = result.ExactDegrees is null ? null : MathFormatting.ToText(result.ExactDegrees, "The angle in degrees");

    private readonly string[] storedEntries = result.Entries.Count > MathLimits.MAX_ENTRIES_SHOWN_IN_FULL ? [..result.Entries.Select((entry, index) => MathFormatting.ToText(entry, $"Entry {index + 1} of the result"))] : [];

    /// <summary>
    /// Whether the result is too long to be copied into the next call, so that it belongs into a file.
    /// </summary>
    public bool IsWorthStoring => this.storedEntries.Length > 0;

    /// <summary>
    /// Whether the entries lose nothing when they are rounded, or cannot be rounded at all: whole numbers and variables.
    /// </summary>
    private bool IsShownExactly { get; } = result.Decimals.Count == 0 || result.Entries.All(entry => entry is Entity.Number.Integer);

    /// <summary>
    /// The result for the store.
    /// </summary>
    /// <param name="toolCallId">The ID of the call.</param>
    /// <returns>The result with its exact entries and their decimals.</returns>
    public NewCalculationResult ToNewResult(string toolCallId)
    {
        var hasDecimals = result.Decimals.Count > 0;
        var rows = this.storedEntries.Select((entry, index) => new CalculationResultRow
        {
            Exact = [entry],
            Decimals = hasDecimals ? [result.Decimals[index]] : null,
        });

        return new(toolCallId, ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID, operationName, "result", CalculationResultKind.VECTOR, this.storedEntries.Length, 1, hasDecimals ? result.Digits : null, this.condition, rows);
    }

    /// <summary>
    /// The answer for the model.
    /// </summary>
    /// <param name="stored">The reference of the stored result, or null when nobody stored it. The model then needs all digits.</param>
    /// <param name="furtherIssues">What the model has to know in addition.</param>
    /// <returns>The answer as JSON.</returns>
    public JsonObject ToJson(StoredCalculationResult? stored = null, params ReadOnlySpan<string> furtherIssues)
    {
        var json = question.DeepClone().AsObject();
        if (stored is not null)
            json["stored_result"] = stored.Id;

        var isRounded = stored is not null && !this.IsShownExactly;
        if (!isRounded)
        {
            json["result"] = result.Text;
            json["result_latex"] = result.Latex;
        }

        if (this.condition is not null)
            json["condition"] = this.condition;

        if (result.Decimals.Count > 0)
        {
            if (result.Value is Entity.Matrix)
                json["decimals"] = new JsonArray([..(isRounded ? result.RoundedDecimals : result.Decimals).Select(text => JsonValue.Create(text))]);
            else
                json["decimal"] = result.Decimals[0];

            json["digits"] = isRounded ? Math.Min(result.Digits, MathLimits.ROUNDED_DIGITS) : result.Digits;
        }

        if (result.Degrees is not null)
            json["degrees"] = result.Degrees;

        if (this.exactDegrees is not null)
            json["degrees_exact"] = this.exactDegrees;

        json["verification"] = result.Verification.ResultName;
        string[] allIssues = [..issues, ..furtherIssues];
        if (allIssues.Length > 0)
            json["issues"] = new JsonArray([..allIssues.Select(issue => JsonValue.Create(issue))]);

        return json;
    }

    private static string? Combine(IReadOnlyList<string> conditions)
    {
        string[] different = [..conditions.Distinct(StringComparer.Ordinal)];
        return different.Length switch
        {
            0 => null,
            1 => different[0],
            _ => MathFormatting.EnsureLength(string.Join(" and ", different.Select(condition => $"({condition})")), CONDITION_NAME),
        };
    }
}