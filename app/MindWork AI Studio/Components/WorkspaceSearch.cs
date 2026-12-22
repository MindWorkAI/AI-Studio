namespace AIStudio.Components;

/// <summary>
/// The search of the chat page, which its field in the bar above the list and the chat, the list, and
/// the find row of the open chat share: the text the user typed, whether the list still searches the
/// contents of the chats, and whether the list shows the open chat among its hits.
/// </summary>
/// <remarks>
/// The chat page owns the search and hands it to all of them, which talk through it. A text passed
/// through the page would have the page render anew with every key the user types, the open chat
/// included. The search also outlives the list, which the page creates anew whenever the sidebar shows
/// up again.
/// </remarks>
public sealed class WorkspaceSearch
{
    /// <summary>
    /// What the user typed into the field.
    /// </summary>
    public string Text { get; private set; } = string.Empty;

    /// <summary>
    /// Whether the list searches the contents of the chats, after it showed the chats found by name.
    /// </summary>
    public bool IsSearchingContents { get; private set; }

    /// <summary>
    /// Whether the list shows the open chat: always without a search, and during one only while the open
    /// chat is a hit. The title of the chat leads into the list only while it does.
    /// </summary>
    public bool IsOpenChatListed { get; private set; } = true;

    /// <summary>
    /// Tells the list that the text changed, which then searches anew.
    /// </summary>
    public event Action? TextChanged;

    /// <summary>
    /// Tells the field that the list started or stopped searching the contents.
    /// </summary>
    public event Action? IsSearchingContentsChanged;

    /// <summary>
    /// Tells the open chat that its title leads into the list or no longer does.
    /// </summary>
    public event Action? IsOpenChatListedChanged;

    /// <summary>
    /// Asks the find row of the open chat to step to the next match, with 1, or the previous one, with -1.
    /// </summary>
    public event Action<int>? FindInChatRequested;

    public void FindInChat(int direction) => this.FindInChatRequested?.Invoke(direction);

    public void SetText(string? text)
    {
        text ??= string.Empty;
        if (text == this.Text)
            return;

        this.Text = text;
        this.TextChanged?.Invoke();
    }

    public void SetSearchingContents(bool isSearching)
    {
        if (isSearching == this.IsSearchingContents)
            return;

        this.IsSearchingContents = isSearching;
        this.IsSearchingContentsChanged?.Invoke();
    }

    public void SetOpenChatListed(bool isListed)
    {
        if (isListed == this.IsOpenChatListed)
            return;

        this.IsOpenChatListed = isListed;
        this.IsOpenChatListedChanged?.Invoke();
    }
}