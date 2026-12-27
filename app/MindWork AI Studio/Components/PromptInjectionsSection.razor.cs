using AIStudio.Tools.Security;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// The section below an answer which lists what the prompt injection filter removed from its content.
/// </summary>
/// <remarks>
/// Made by AI Studio, never by the model: the model does not learn what was removed. It starts folded,
/// since most users only need to know that something was removed, and its table exists only while it is open.
/// </remarks>
public partial class PromptInjectionsSection : MSGComponentBase
{
    /// <summary>
    /// What was removed, with one record per source.
    /// </summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<PromptInjectionRecord> Records { get; set; } = [];

    private bool isExpanded;

    private string Heading => string.Format(T("Possible prompt injections ({0})"), this.Records.Sum(record => record.RedactedCount).CompactCount());

    private string ToggleTooltip => this.isExpanded ? T("Hide the removed passages") : T("Show the removed passages");

    private void Toggle() => this.isExpanded = !this.isExpanded;
}