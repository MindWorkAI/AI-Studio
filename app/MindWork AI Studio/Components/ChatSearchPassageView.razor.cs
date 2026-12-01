using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Where a chat holds the words of the search, in the tooltip of the chat in the workspace list: one line
/// for each word, so that the user sees that the chat holds all of them, each with its word marked.
/// </summary>
/// <remarks>
/// Only the passages themselves, whether from a message, the name of an attached file, a source, or the
/// name of the chat, for a word which only the name holds. Two words in the same place share one line,
/// which marks both. A line marks only its own words, not other words of the search inside words of its own, such
/// as "is" in "this". The marks take the strong tint, since the soft one hardly shows on the dark
/// background of a tooltip. The text stays upright: a mark behind slanted letters looks misplaced.
/// </remarks>
public partial class ChatSearchPassageView : ComponentBase
{
    /// <summary>
    /// How long the pointer rests before a tooltip of the search shows, so that tooltips do not flash
    /// while the pointer crosses the list.
    /// </summary>
    public const double TOOLTIP_DELAY = 500;

    /// <summary>
    /// The style of the content of a tooltip of the search: a passage wraps instead of running across
    /// the window.
    /// </summary>
    public const string TOOLTIP_CONTENT_STYLE = "max-width: 18rem; text-align: start;";

    /// <summary>
    /// Where in the chat the search found the words, one passage for each word.
    /// </summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<ChatSearchPassage> Passages { get; set; } = [];

    /// <summary>
    /// The lines of the tooltip: each place once, in the order of the words, with the words it shows.
    /// </summary>
    private IEnumerable<(string Text, IReadOnlyList<string> Terms)> Lines => this.Passages
        .GroupBy(passage => passage.Text, StringComparer.Ordinal)
        .Select(group => (group.Key, (IReadOnlyList<string>)group.Select(passage => passage.Term).ToList()));
}