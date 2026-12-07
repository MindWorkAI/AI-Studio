namespace AIStudio.Tools.Word;

/// <summary>
/// What an export writes into a Word template: the values of its slots and the content of its regions.
/// </summary>
/// <remarks>
/// Only the check of the answer of the AI task which fills templates makes a plan, see
/// DocumentTemplateFillingChecker. Every ID in it exists in the outline and the analysis of the template, every value
/// fits its slot, and every block of the content is placed once, replaced by blocks written anew, or left out on
/// purpose, so that the writer can trust the plan and change nothing before it is sure the whole plan fits the document.
/// </remarks>
/// <param name="Slots">The values of the slots, by their IDs; a slot of the role VALUE without an entry stays unfilled.</param>
/// <param name="Regions">The content of the regions, by their IDs; a region without an entry keeps its blocks.</param>
/// <param name="Unfilled">The IDs of the slots which stay unfilled: those whose value the content does not give, and those which only show how to use the template; the setting UnfilledFields says what becomes of them.</param>
/// <param name="Rewritten">The Markdown of the blocks which the AI task wrote anew so that the content fits the template, e.g., a table split into the statements a template asks for; WordBlockReference.OfRewritten refers to them.</param>
public sealed record WordFillPlan(IReadOnlyDictionary<string, WordSlotFill> Slots, IReadOnlyDictionary<string, WordRegionFill> Regions, IReadOnlyList<string> Unfilled, IReadOnlyList<string> Rewritten)
{
    /// <summary>
    /// The IDs of the slots of placeholders whose value AI Studio makes itself, e.g., a table of contents.
    /// </summary>
    public IReadOnlyList<string> Generated { get; init; } = [];

    /// <summary>
    /// The rows of tables of a prepared template which repeat for each entry, with their entries.
    /// </summary>
    public IReadOnlyList<WordCollectionFill> Collections { get; init; } = [];

    /// <summary>
    /// The indexes of the blocks of the content which the AI task left out, in the order of the content, e.g., a
    /// remark of the model to the user. The document lacks them, so the export tells the user about them.
    /// </summary>
    public IReadOnlyList<int> Omitted { get; init; } = [];
}