namespace AIStudio.Tools.Word;

/// <summary>
/// What an export writes into a Word template: the values of its slots and the content of its regions.
/// </summary>
/// <remarks>
/// Only the check of the answer of the AI task which fills templates makes a plan, see
/// DocumentTemplateFillingChecker. Every ID in it exists in the outline and the analysis of the template, every value
/// fits its slot, and every block of the content is placed once or left out on purpose, so that the writer can
/// trust the plan and change nothing before it is sure the whole plan fits the document.
/// </remarks>
/// <param name="Slots">The values of the slots, by their IDs; a slot of the role VALUE without an entry stays unfilled.</param>
/// <param name="Regions">The content of the regions, by their IDs; a region without an entry keeps its blocks.</param>
public sealed record WordFillPlan(IReadOnlyDictionary<string, WordSlotFill> Slots, IReadOnlyDictionary<string, WordRegionFill> Regions);