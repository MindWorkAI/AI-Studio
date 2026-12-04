namespace AIStudio.Tools.Word;

/// <summary>
/// How an export into a Word template which it should fill ended, and what of the content the document lacks.
/// </summary>
/// <remarks>
/// A plan may leave blocks of the content out for a reason, e.g., a remark of the model to the user, see
/// WordFillPlan.Omitted. The user hears about them, since the model may be wrong about a block. When the export writes
/// the content in place of the body of the template instead, the document holds the whole content, and nothing counts
/// as left out.
/// </remarks>
/// <param name="Outcome">How the export ended.</param>
/// <param name="OmittedBlocks">The indexes of the blocks of the content which the document lacks, in their order; empty unless the template was filled.</param>
public sealed record WordFillResult(WordFillOutcome Outcome, IReadOnlyList<int> OmittedBlocks)
{
    /// <summary>
    /// The result of an export which did not follow a plan, so that the document lacks nothing of the content.
    /// </summary>
    /// <param name="outcome">How the export ended.</param>
    /// <returns>The result.</returns>
    public static WordFillResult Of(WordFillOutcome outcome) => new(outcome, []);
}