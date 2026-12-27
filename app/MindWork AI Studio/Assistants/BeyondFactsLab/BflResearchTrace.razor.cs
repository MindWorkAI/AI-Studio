using AIStudio.Components;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// Shows what left AI Studio for a search of the BeyondFacts Lab: the queries sent to the web search and the pages
/// opened, so that the person can check that nothing else of their preparation went out.
/// </summary>
/// <remarks>
/// The searches of the research, of the research on a person, and of a story show it alike.
/// </remarks>
public partial class BflResearchTrace : MSGComponentBase
{
    /// <summary>
    /// Gets or sets the queries the search sent to the web search, in the order it sent them.
    /// </summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<string> SearchQueries { get; set; } = [];

    /// <summary>
    /// Gets or sets the pages the search opened, in the order it opened them.
    /// </summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<BflResearchPage> Pages { get; set; } = [];
}