namespace AIStudio.Tools;

/// <summary>
/// A chat which a search found.
/// </summary>
/// <param name="Chat">The chat.</param>
/// <param name="NameMatched">Whether its own name holds all words.</param>
/// <param name="Passages">Where the chat holds the words, one passage for each word, in the order of the search, as
/// soon as its messages, attached files, or sources hold any of them: a word only its name holds shows the name, so that
/// every word shows alike. Empty when the chat holds the words in its name alone, which the list shows marked.</param>
public readonly record struct WorkspaceSearchResult(WorkspaceTreeChat Chat, bool NameMatched, IReadOnlyList<ChatSearchPassage> Passages);