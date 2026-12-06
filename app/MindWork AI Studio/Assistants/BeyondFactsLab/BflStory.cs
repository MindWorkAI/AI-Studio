using System.Text.Json.Serialization;

namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// A story of the window "Another reality" in the step "Values and perspectives" of the BeyondFacts Lab: a short scene
/// from the perspective of people whom the person has considered little so far.
/// </summary>
/// <remarks>
/// A story is either a fictional scene, which the AI wrote, or the summary of a text which the web search found and the
/// lab read, see Kind. The lab settles the kind when it tells the story and stores it, since the addresses which the
/// tools found live only as long as the request, see BflStoryVerification. Besides the story, it keeps what left AI
/// Studio for its search: the perspective, the topic of the event if the search received it, the queries, and the
/// pages, so that the person can check that nothing else of their preparation went out.
/// </remarks>
public sealed class BflStory
{
    /// <summary>
    /// How many characters a perspective has at most.
    /// </summary>
    public const int MAX_PERSPECTIVE_CHARACTERS = 200;

    /// <summary>
    /// How many characters the text of a story keeps at most; a scene has about 100 to 150 words.
    /// </summary>
    public const int MAX_TEXT_CHARACTERS = 3_000;

    /// <summary>
    /// How many characters the author or the work of a text has at most.
    /// </summary>
    public const int MAX_SOURCE_CHARACTERS = 300;

    /// <summary>
    /// How many characters a quotation from a text has at most, so that it stays a short quotation.
    /// </summary>
    public const int MAX_QUOTE_CHARACTERS = 200;

    /// <summary>
    /// Gets or sets the ID of the story.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets what the story is: a fictional scene or the summary of a text.
    /// </summary>
    public BflStoryKind Kind { get; set; } = BflStoryKind.FICTIONAL_SCENE;

    /// <summary>
    /// Gets or sets from whose perspective the story tells, as the person entered or confirmed it.
    /// </summary>
    public string Perspective { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the story: the scene, or the summary of the text in the words of the lab.
    /// </summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the author of the text; empty for a fictional scene.
    /// </summary>
    public string Author { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the title of the text or of the work it belongs to; empty for a fictional scene.
    /// </summary>
    public string Work { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the address of the page with the text, which the web search found and the lab read; empty for a
    /// fictional scene.
    /// </summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a short quotation which stands word for word on that page; empty when there is none.
    /// </summary>
    public string Quote { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets what became of the search for a text before the lab told the story.
    /// </summary>
    public BflStorySearchOutcome SearchOutcome { get; set; } = BflStorySearchOutcome.NOT_SEARCHED;

    /// <summary>
    /// Gets or sets the topic of the event which the search received; empty when it received only the perspective,
    /// e.g., for an event which is not public, or when the lab did not search.
    /// </summary>
    public string SearchedEventTopic { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the queries the search sent to the web search, in the order it sent them.
    /// </summary>
    public List<string> SearchQueries { get; set; } = [];

    /// <summary>
    /// Gets or sets the pages the search opened, in the order it opened them.
    /// </summary>
    public List<BflResearchPage> Pages { get; set; } = [];

    /// <summary>
    /// Gets or sets when the lab told the story.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>
    /// Gets whether the lab searched the web for this story, so that the perspective left AI Studio.
    /// </summary>
    [JsonIgnore]
    public bool WasSearched => this.SearchOutcome is not BflStorySearchOutcome.NOT_SEARCHED;
}