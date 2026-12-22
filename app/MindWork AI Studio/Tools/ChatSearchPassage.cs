namespace AIStudio.Tools;

/// <summary>
/// What shows where in a chat the search found one of its words: the passage of a message, sent or not,
/// the name of an attached file, or the title and address of a source.
/// </summary>
/// <param name="Kind">Where the search found the word.</param>
/// <param name="Text">The text to show, in which the word gets marked.</param>
/// <param name="Term">The word of the search which the passage shows.</param>
public readonly record struct ChatSearchPassage(ChatSearchPassageKind Kind, string Text, string Term);