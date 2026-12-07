namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// What the agent of the search for literature answered about the text it found, see BflStoryAnswer.ReadLiterature.
/// </summary>
/// <remarks>
/// It is what the model wrote, not yet what the lab believes: only BflStoryVerification decides whether the lab tells
/// it as literature.
/// </remarks>
/// <param name="Author">The author of the text, as the page names them, in one line.</param>
/// <param name="Work">The title of the text and where it appeared, in one line.</param>
/// <param name="Url">The address of the page the agent says it read: a complete address of a web page.</param>
/// <param name="Story">The summary of the text in the words of the model, limited to BflStory.MAX_TEXT_CHARACTERS.</param>
/// <param name="Quote">A short quotation from the page; empty without one.</param>
public sealed record BflLiteratureAnswer(string Author, string Work, string Url, string Story, string Quote);