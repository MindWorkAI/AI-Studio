using System.Globalization;

using AIStudio.Components;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// Shows a story of the window "Another reality" of the BeyondFacts Lab with what it is: a fictional scene, or the
/// summary of a published text with its source, and what left AI Studio for its search.
/// </summary>
/// <remarks>
/// The label of a story always stands above its text, so that the person never takes a scene for a report about real
/// people, nor a summary for the text itself.
/// </remarks>
public partial class BflStoryView : MSGComponentBase
{
    /// <summary>
    /// Gets or sets the story to show.
    /// </summary>
    [Parameter, EditorRequired]
    public BflStory Story { get; set; } = new();

    private static CultureInfo Culture => Tools.PluginSystem.I18N.I.Culture;

    private bool IsLiterature => this.Story.Kind is BflStoryKind.LITERATURE;

    /// <summary>
    /// Gets the line which names the text a summary comes from.
    /// </summary>
    private string SourceLine => string.Format(Culture, T("Summary of a text by {0}: {1}"), this.Story.Author, this.Story.Work);

    /// <summary>
    /// Gets what the search of the story received.
    /// </summary>
    private string SearchReceived => this.Story.SearchedEventTopic.Length is 0
        ? string.Format(Culture, T("The web search received the perspective '{0}' only."), this.Story.Perspective)
        : string.Format(Culture, T("The web search received the perspective '{0}' and the topic of the event '{1}'."), this.Story.Perspective, this.Story.SearchedEventTopic);
}