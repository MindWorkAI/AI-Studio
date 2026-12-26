using System.Diagnostics;

namespace AIStudio.AIOperations.DocumentTemplateFilling;

/// <summary>
/// A value which does not fit its slot in a Word template.
/// </summary>
/// <remarks>
/// The model which fills a template learns the reason in English. A tool which fills one shows it to the user as well, so it
/// words the reason in the language of the app, see DocumentTemplateRefusals.DoesNotFit.
/// </remarks>
/// <param name="Kind">Why it does not fit.</param>
/// <param name="Slot">The ID of the slot, which is its name for a placeholder of AI Studio.</param>
/// <param name="Actual">How many characters or lines the value has; null when the number of them is not the reason.</param>
/// <param name="Limit">How many of them the slot takes; null when the number of them is not the reason.</param>
public sealed record SlotValueIssue(SlotValueIssueKind Kind, string Slot, int? Actual = null, int? Limit = null)
{
    /// <summary>
    /// Says why the value does not fit, for the model which wrote it.
    /// </summary>
    public string DescribeForAI() => this.Kind switch
    {
        SlotValueIssueKind.NEITHER_TRUE_NOR_FALSE => $"The AI gave the check box {this.Slot} a value other than true or false.",
        SlotValueIssueKind.NO_DATE => $"The AI gave the slot {this.Slot} a date which is not of the form YYYY-MM-DD.",
        SlotValueIssueKind.NO_TIME => $"The AI gave the slot {this.Slot} a time which is not of the form HH:mm.",
        SlotValueIssueKind.NO_NUMBER => $"The AI gave the slot {this.Slot} a number which holds no digit.",
        SlotValueIssueKind.NOT_IN_LIST => $"The AI chose a value for the slot {this.Slot} which its list does not offer.",
        SlotValueIssueKind.TOO_LONG => $"The AI wrote {this.Actual} characters into the slot {this.Slot}, which takes {this.Limit} at most.",
        SlotValueIssueKind.TOO_MANY_LINES => $"The AI wrote {this.Actual} lines into the slot {this.Slot}, which has room for {this.Limit} only.",
        _ => throw new UnreachableException($"A value does not fit the slot {this.Slot}, but for no known reason ({this.Kind}).")
    };
}