namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// What became of the search for a text before the BeyondFacts Lab told a story of the window "Another reality".
/// </summary>
/// <remarks>
/// The names are stored, so they never change.
/// </remarks>
public enum BflStorySearchOutcome
{
    /// <summary>
    /// The lab did not search, e.g., because no web search is set up; the story is a fictional scene.
    /// </summary>
    NOT_SEARCHED,

    /// <summary>
    /// The search found a text whose source the lab could check; the story summarizes it.
    /// </summary>
    VERIFIED_SOURCE,

    /// <summary>
    /// The search found no text whose source the lab could check; the story is a fictional scene.
    /// </summary>
    NO_VERIFIED_SOURCE,
}