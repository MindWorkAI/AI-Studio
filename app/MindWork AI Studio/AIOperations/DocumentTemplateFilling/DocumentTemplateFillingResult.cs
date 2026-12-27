using AIStudio.Tools.Word;

namespace AIStudio.AIOperations.DocumentTemplateFilling;

/// <summary>
/// The result of filling a Word template.
/// </summary>
/// <param name="IsAnswered">Whether the model gave a usable answer.</param>
/// <param name="Reason">Why the model gave no usable answer; empty when it gave one.</param>
/// <param name="Plan">What goes where; null unless IsAnswered is true.</param>
public sealed record DocumentTemplateFillingResult(bool IsAnswered, string Reason, WordFillPlan? Plan)
{
    /// <summary>
    /// The value which is the reason, for whoever tells the user in the language of the app; null when something else is.
    /// </summary>
    public SlotValueIssue? ValueIssue { get; private init; }

    /// <summary>
    /// A filling without a usable answer, e.g., because the model gave none or its JSON did not fit the template.
    /// </summary>
    /// <param name="reason">Why there is no usable answer.</param>
    /// <param name="valueIssue">The value which is the reason; null when something else is.</param>
    /// <returns>The result, with IsAnswered being false.</returns>
    public static DocumentTemplateFillingResult NotAnswered(string reason, SlotValueIssue? valueIssue = null) => new(false, reason, null) { ValueIssue = valueIssue };
}