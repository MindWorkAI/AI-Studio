namespace AIStudio.Tools;

/// <summary>
/// Where in a chat the search found a word, see <see cref="ChatSearchPassage"/>.
/// </summary>
public enum ChatSearchPassageKind
{
    /// <summary>
    /// In the text of one of its messages, the one the user has not sent yet included.
    /// </summary>
    MESSAGE,

    /// <summary>
    /// In the name of a file attached to one of its messages.
    /// </summary>
    ATTACHED_FILE,

    /// <summary>
    /// In the title or the address of one of its sources.
    /// </summary>
    SOURCE,

    /// <summary>
    /// In its own name only, for a chat which holds other words of the search inside, so that every word
    /// shows where the chat holds it, see WorkspaceSearchResult.Passages.
    /// </summary>
    NAME,
}