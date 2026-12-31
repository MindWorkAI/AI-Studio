using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.Services.MailboxChanges;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows what the AI changed in mailboxes, and lets the user undo it: below the answer which made the changes, or at the
/// end of the chat for those which no answer lists.
/// </summary>
/// <remarks>
/// The answer knows only the ids of the changes. The journal knows the rest, and also whether they belong to this chat,
/// so the copy of a chat shows none.
/// </remarks>
public partial class MailboxChangesList : MSGComponentBase
{
    /// <summary>
    /// The chat.
    /// </summary>
    [Parameter, EditorRequired]
    public Guid ChatId { get; set; }

    /// <summary>
    /// The changes to show, or for the end of the chat, those which the answers show.
    /// </summary>
    [Parameter, EditorRequired]
    public IReadOnlyCollection<Guid> ChangeIds { get; set; } = [];

    /// <summary>
    /// Whether to show every change of the chat but the given ones.
    /// </summary>
    [Parameter]
    public bool ShowsRemaining { get; set; }

    [Inject]
    private MailboxChangeService MailboxChangeService { get; init; } = null!;

    [Inject]
    private ILogger<MailboxChangesList> Logger { get; init; } = null!;

    private Guid loadedChatId;
    private HashSet<Guid>? loadedChangeIds;
    private IReadOnlyList<MailboxChangeOverview> changes = [];

    #region Overrides of ComponentBase

    protected override async Task OnParametersSetAsync()
    {
        await base.OnParametersSetAsync();
        if (this.loadedChangeIds is not null && this.loadedChatId == this.ChatId && this.loadedChangeIds.SetEquals(this.ChangeIds))
            return;

        if (this.loadedChatId != this.ChatId)
            this.changes = [];

        this.loadedChatId = this.ChatId;
        this.loadedChangeIds = [..this.ChangeIds];
        await this.LoadAsync();
    }

    #endregion

    private async Task LoadAsync()
    {
        if (this.loadedChangeIds is not { } changeIds)
            return;

        try
        {
            var changesOfChat = await this.MailboxChangeService.GetChangesAsync(this.ChatId, CancellationToken.None);

            // The parameters may have changed while the journal was read. Then, another call shows what they ask for:
            if (ReferenceEquals(changeIds, this.loadedChangeIds))
                this.changes = changesOfChat.Where(overview => changeIds.Contains(overview.Change.Id) != this.ShowsRemaining && HasChangedMails(overview)).ToList();
        }
        catch (Exception exception)
        {
            this.Logger.LogError(exception, "Could not read which changes the AI made in mailboxes.");
        }
    }

    /// <summary>
    /// Whether there is anything to tell: the server may have refused to change any mail.
    /// </summary>
    private static bool HasChangedMails(MailboxChangeOverview overview) => overview.UndoableCount > 0 || overview.Count(MailChangeState.UNDONE) > 0;
}