using AIStudio.Tools.PluginSystem;
using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// A question mark which shows an explanation, and beside a tool or the data sources what to try.
/// </summary>
/// <remarks>
/// It keeps descriptions out of a page which would otherwise read mostly as text, such as the
/// description of a tool or the help of a setting, without hiding them for good. Help which needs more
/// room, such as examples, unfolds below its field instead, see FilePatternSelection.<br/><br/>
/// Whoever receives requests to try, through RequestChosen, gets a card in place of the tooltip: the
/// explanation and, while there are any, the requests. The card is a <see cref="CompactMenu"/>, so the
/// pointer resting on the question mark shows the very card a click shows, and a click keeps it open.
/// Only who offers the requests knows what one does, so the card hands it on and closes. The help of a
/// setting offers none and stays a tooltip.
/// </remarks>
public partial class HelpTooltip : ComponentBase
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(HelpTooltip).Namespace, nameof(HelpTooltip));

    /// <summary>
    /// The explanation. Screen readers read it as the name of the question mark.
    /// </summary>
    [Parameter]
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Where the tooltip opens; the card always opens below the question mark.
    /// </summary>
    [Parameter]
    public Placement Placement { get; set; } = Placement.Top;

    /// <summary>
    /// Requests which show what the explained thing can do, see IToolImplementation.GetTryRequests.
    /// </summary>
    /// <remarks>
    /// Empty whenever nothing could come of them right now, such as for a tool which cannot be used:
    /// the card then shows the explanation alone, so the question mark looks and acts the same.
    /// </remarks>
    [Parameter]
    public IReadOnlyList<string> Requests { get; set; } = [];

    /// <summary>
    /// Receives the request somebody chose. Given, the question mark opens the card.
    /// </summary>
    [Parameter]
    public EventCallback<string> RequestChosen { get; set; }

    private string TryLabel => TB("Try");
}