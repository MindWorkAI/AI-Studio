namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// What the search for literature of the BeyondFacts Lab did and found, see BflStoryTeller.
/// </summary>
/// <remarks>
/// The lab keeps what left AI Studio with the story, whether it tells the text it found or a scene in its place.
/// </remarks>
/// <param name="EventTopic">The topic of the event the search received; empty when it received none.</param>
/// <param name="SearchQueries">The queries the agent sent to the web search, in the order it sent them.</param>
/// <param name="Pages">The pages the agent opened, in the order it opened them.</param>
/// <param name="Literature">The text the agent found, as BflStoryVerification checked it; null when it found none the lab could check.</param>
public sealed record BflLiteratureSearch(string EventTopic, IReadOnlyList<string> SearchQueries, IReadOnlyList<BflResearchPage> Pages, BflLiteratureAnswer? Literature);