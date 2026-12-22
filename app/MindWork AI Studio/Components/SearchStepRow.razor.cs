using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// A row in the yellow of the search, which tells how far the user got through what the search found
/// in the open chat, and steps from one match to the next with its arrows, see ChatFindBar. The list
/// of workspaces has none: it shows only what the search found.
/// </summary>
public partial class SearchStepRow : MSGComponentBase
{
    /// <summary>
    /// What the row says, such as how many results there are and which one is the current one.
    /// </summary>
    [Parameter, EditorRequired]
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Whether there is anything to step to.
    /// </summary>
    [Parameter]
    public bool CanStep { get; set; }

    /// <summary>
    /// The tooltip and the accessible name of the arrow to the previous result.
    /// </summary>
    [Parameter, EditorRequired]
    public string PreviousLabel { get; set; } = string.Empty;

    /// <summary>
    /// The tooltip and the accessible name of the arrow to the next result.
    /// </summary>
    [Parameter, EditorRequired]
    public string NextLabel { get; set; } = string.Empty;

    /// <summary>
    /// Asks to step to the previous result, with -1, or to the next one, with 1.
    /// </summary>
    [Parameter]
    public EventCallback<int> StepRequested { get; set; }

    /// <summary>
    /// Classes for the outside of the row, such as its margins.
    /// </summary>
    [Parameter]
    public string? Class { get; set; }

    private string Classes => string.IsNullOrWhiteSpace(this.Class) ? "search-step-row" : $"search-step-row {this.Class}";
}