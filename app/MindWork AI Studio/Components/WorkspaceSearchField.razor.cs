using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace AIStudio.Components;

/// <summary>
/// The field of the search, in the bar above the list of workspaces and the chat.
/// </summary>
/// <remarks>
/// It hands what the user types to the list and to the open chat through the search. While the list
/// shows beside the chat, the search covers both: the list shows only what it found, see Workspaces,
/// and the open chat counts and marks its matches, see ChatFindBar. While the list is hidden, or there
/// is none, the search covers the open chat only. Enter steps to the next match in the open chat, and
/// Shift+Enter to the previous one, as the find of a browser does; it never sends anything. The clear
/// button of the field and Escape take back the text. While the list searches inside the chats, a thin
/// line at the bottom of the field shows it.
/// </remarks>
public partial class WorkspaceSearchField : MSGComponentBase
{
    [Parameter, EditorRequired]
    public WorkspaceSearch Search { get; set; } = null!;

    /// <summary>
    /// Whether the list of workspaces shows beside the chat, so that the search covers it as well.
    /// </summary>
    [Parameter]
    public bool IsListSearched { get; set; }

    private string Placeholder => this.IsListSearched ? T("Search chats") : T("Search this chat");

    /// <summary>
    /// The classes of the field, which stays wide while it holds a search, also once the user left it.
    /// </summary>
    private string FieldClasses => string.IsNullOrEmpty(this.Search.Text) ? "search-field" : "search-field has-search";

    /// <summary>
    /// What the search covers, which also tells what the content of a chat is: its messages, the one being
    /// written included, the names of its attached files, and its sources.
    /// </summary>
    private string CoverageText => this.IsListSearched
        ? T("Searches the names of chats and workspaces, and the content of the chats")
        : T("Searches the content of the open chat");

    #region Overrides of ComponentBase

    protected override async Task OnInitializedAsync()
    {
        this.Search.IsSearchingContentsChanged += this.OnIsSearchingContentsChanged;
        await base.OnInitializedAsync();
    }

    #endregion

    private void TextChanged(string? text) => this.Search.SetText(text);

    private void KeyDown(KeyboardEventArgs args)
    {
        switch (args.Key)
        {
            // Escape takes back what the user typed, as the clear button of the field does:
            case "Escape":
                this.Search.SetText(string.Empty);
                break;

            case "Enter":
                this.Search.FindInChat(args.ShiftKey ? -1 : 1);
                break;
        }
    }

    private void OnIsSearchingContentsChanged() => this.InvokeAsync(this.StateHasChanged).Observe($"{nameof(WorkspaceSearchField)}: showing the progress of the search");

    #region Overrides of MSGComponentBase

    protected override void DisposeResources()
    {
        this.Search.IsSearchingContentsChanged -= this.OnIsSearchingContentsChanged;
        base.DisposeResources();
    }

    #endregion
}