using AIStudio.Dialogs;
using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services.MailboxChanges;

using Microsoft.AspNetCore.Components;

using DialogOptions = AIStudio.Dialogs.DialogOptions;

namespace AIStudio.Components;

/// <summary>
/// One change the AI made in a mailbox, with the button which undoes it.
/// </summary>
/// <remarks>
/// Undoing goes on in its service when the user leaves the chat. This component only shows how it stands.
/// </remarks>
public partial class MailboxChangeEntry : MSGComponentBase
{
    /// <summary>
    /// The change, and what became of its mails.
    /// </summary>
    [Parameter, EditorRequired]
    public MailboxChangeOverview Overview { get; set; } = null!;

    /// <summary>
    /// Fires when somebody undid the change, so what became of its mails has to be read again.
    /// </summary>
    [Parameter]
    public EventCallback Undone { get; set; }

    [Inject]
    private MailboxChangeService MailboxChangeService { get; init; } = null!;

    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    private bool isAsking;
    private bool isStopping;

    private string? MailboxName => this.IsMailboxThere ? this.SettingsManager.ConfigurationData.Mailboxes.First(mailbox => mailbox.Id == this.Overview.Change.MailboxId).Name : null;

    private bool IsMailboxThere => this.SettingsManager.HasMailbox(this.Overview.Change.MailboxId);

    private bool CanBeUndone => this.Overview.UndoableCount > 0 && this.IsMailboxThere;

    #region Overrides of MSGComponentBase

    protected override async Task OnInitializedAsync()
    {
        this.MailboxChangeService.UndoStateChanged += this.OnUndoStateChanged;
        await base.OnInitializedAsync();
    }

    protected override void DisposeResources() => this.MailboxChangeService.UndoStateChanged -= this.OnUndoStateChanged;

    #endregion

    /// <remarks>
    /// Fires on the thread of whoever undoes the change.
    /// </remarks>
    private void OnUndoStateChanged(Guid changeId)
    {
        if (changeId == this.Overview.Change.Id)
            _ = this.InvokeAsync(this.ShowUndoStateAsync);
    }

    private async Task ShowUndoStateAsync()
    {
        if (this.MailboxChangeService.GetUndoState(this.Overview.Change.Id) is { IsRunning: false })
        {
            this.isStopping = false;
            await this.Undone.InvokeAsync();
        }

        this.StateHasChanged();
    }

    private async Task UndoAsync()
    {
        if (this.isAsking || !this.CanBeUndone)
            return;

        this.isAsking = true;
        try
        {
            var change = this.Overview.Change;
            if (await this.MailboxChangeService.PreviewUndoAsync(change, CancellationToken.None) is not { } preview)
            {
                await this.MessageBus.SendError(new(AppIcons.MAILBOX, T("The mails cannot be changed back right now, because the index of the mailbox cannot be reached.")));
                return;
            }

            var dialogParameters = new DialogParameters<ConfirmDialog>
            {
                { dialog => dialog.MarkdownBody, MailboxChangeTexts.AskToUndo(change.Action, preview) },
            };

            var dialogReference = await this.DialogService.ShowAsync<ConfirmDialog>(T("Undo Change"), dialogParameters, DialogOptions.FULLSCREEN);
            if (await dialogReference.Result is null or { Canceled: true })
                return;

            // Outside the context of this component, since it goes on without it:
            _ = Task.Run(() => this.MailboxChangeService.UndoAsync(change));
        }
        finally
        {
            this.isAsking = false;
        }
    }

    private void Stop()
    {
        this.isStopping = true;
        this.MailboxChangeService.StopUndo(this.Overview.Change.Id);
    }
}