using AIStudio.Tools.FileSearch;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// A button next to the paperclip which shows how many folders the user chose for a chat, and opens their list.
/// </summary>
/// <remarks>
/// The paperclip holds the files of the message being written and starts empty again after each one,
/// while the folders stay with the whole chat, see ChatThread.SearchFolders. Without a mark of their
/// own, nothing in the composer would show that a folder dropped onto the chat counts for every later
/// message. The list is the same as in the tool selection, below the tools which work with files.
/// </remarks>
public partial class ChatSearchFoldersButton : MSGComponentBase
{
    /// <summary>
    /// The folders the user chose for the chat, as full paths.
    /// </summary>
    [Parameter]
    public IReadOnlyList<string> Folders { get; set; } = [];

    [Parameter]
    public EventCallback<List<string>> FoldersChanged { get; set; }

    /// <summary>
    /// Whether the AI finds and reads files in this chat.
    /// </summary>
    [Parameter]
    public bool ReadsFiles { get; set; }

    /// <summary>
    /// Whether the AI writes files in this chat.
    /// </summary>
    [Parameter]
    public bool WritesFiles { get; set; }

    /// <summary>
    /// Whether the folders cannot be changed right now, e.g., while the chat runs. The list opens all the same.
    /// </summary>
    [Parameter]
    public bool Disabled { get; set; }

    private bool isListOpen;

    /// <summary>
    /// Whether the button shows: while the chat has folders, or while their list is open.
    /// </summary>
    /// <remarks>
    /// The open list keeps the button, so the list does not vanish under the cursor when the user
    /// removes the last folder. Closing it then takes the button away as well.
    /// </remarks>
    private bool IsShown => this.Folders.Count > 0 || this.isListOpen;

    private string ButtonTooltip => this.Folders.Count switch
    {
        0 => T("Folders of this chat"),
        1 => string.Format(TA("The AI may work with the files in the folder '{0}' in this chat. Click here to see or change the folders."), FileSearchRoots.NameOf(this.Folders[0])),
        _ => string.Format(TA("The AI may work with the files in {0} folders in this chat. Click here to see or change them."), this.Folders.Count)
    };

    private void ToggleList() => this.isListOpen = !this.isListOpen;

    private void Hide() => this.isListOpen = false;
}