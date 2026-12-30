using System.Text.Json.Nodes;

using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// What linear_algebra computed, exactly or numerically, before it is stored.
/// </summary>
/// <remarks>
/// What the model reads depends on whether the result could be stored, so its JSON comes last.
/// </remarks>
internal interface ILinearAlgebraAnswer
{
    /// <summary>
    /// How far the result was checked, together with the stored results it was computed from.
    /// </summary>
    SymbolicVerification Verification { get; }

    /// <summary>
    /// The parts of the result which are too long to be copied into the next call, for the store.
    /// </summary>
    /// <param name="toolCallId">The ID of the call.</param>
    /// <returns>The parts in their order; none for a short result.</returns>
    IEnumerable<NewCalculationResult> ToNewResults(string toolCallId);

    /// <summary>
    /// The answer for the model.
    /// </summary>
    /// <param name="receipts">What came of storing each of the parts; empty when nobody stored any.</param>
    /// <param name="furtherIssues">What the model has to know in addition.</param>
    /// <returns>The answer as JSON.</returns>
    /// <exception cref="MathComputationException">Nobody stored the result, and it is too long to be returned.</exception>
    JsonObject ToJson(IReadOnlyList<CalculationResultReceipt> receipts, params ReadOnlySpan<string> furtherIssues);
}