using AIStudio.Provider;

namespace AIStudio.AIOperations.TextContentCleaning;

/// <summary>
/// The text of a web page after the cleaning.
/// </summary>
/// <param name="Markdown">The cleaned page, or the page as it came when it could not be cleaned.</param>
/// <param name="IsCleaned">Whether a model cleaned the page.</param>
/// <param name="EarlyEnd">Why the provider ended the answer with the cleaned page early, so that the page stays as it came; null when it did not.</param>
public sealed record TextContentCleaningResult(string Markdown, bool IsCleaned, EarlyAnswerEnd? EarlyEnd = null);