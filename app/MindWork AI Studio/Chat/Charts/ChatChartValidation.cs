namespace AIStudio.Chat.Charts;

/// <summary>
/// The outcome of checking a chart spec: either the cleaned spec or the issues which keep it from being shown.
/// </summary>
/// <param name="Spec">The cleaned spec, when there are no issues; otherwise null.</param>
/// <param name="Issues">The issues in English, written for the model, so that it can correct its call.</param>
public sealed record ChatChartValidation(ChatChartSpec? Spec, IReadOnlyList<string> Issues)
{
    /// <summary>
    /// Whether the spec may be shown.
    /// </summary>
    public bool IsValid => this.Spec is not null;
}