using AIStudio.Components;
using AIStudio.Tools.Databases;
using AIStudio.Tools.Mail;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Services;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Dialogs;

/// <summary>
/// Shows a mail of one of the mailboxes of the user, so that they can check what an answer rests on.
/// </summary>
/// <remarks>
/// Only the text of the mail scrolls: the dialog fits the window, see dialog-content-fit in app.css.
/// </remarks>
public partial class MailViewerDialog : MSGComponentBase
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(MailViewerDialog).Namespace, nameof(MailViewerDialog));

    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = null!;

    /// <summary>
    /// The id of the mailbox.
    /// </summary>
    [Parameter]
    public string MailboxId { get; set; } = string.Empty;

    /// <summary>
    /// The id of the mail.
    /// </summary>
    [Parameter]
    public string MailId { get; set; } = string.Empty;

    [Inject]
    private DatabaseClientProvider DatabaseClientProvider { get; init; } = null!;

    [Inject]
    private DataSourceEmbeddingService DataSourceEmbeddingService { get; init; } = null!;

    private MailViewLoader? loader;

    private bool isIndexUnavailable;

    private string title = string.Empty;

    #region Overrides of ComponentBase

    protected override async Task OnInitializedAsync()
    {
        this.title = TB("Mail");
        await base.OnInitializedAsync();
        await this.PrepareAsync();
    }

    #endregion

    /// <remarks>
    /// An index which is not available answers every question with nothing, as if the mail were gone.
    /// </remarks>
    private async Task PrepareAsync()
    {
        var indexStore = await this.DatabaseClientProvider.GetIndexStoreAsync();
        this.isIndexUnavailable = !indexStore.IsAvailable;
        this.loader = indexStore.IsAvailable ? new(this.DataSourceEmbeddingService, indexStore, this.MailboxId, this.MailId) : null;
    }

    private void ShowSubject(string subject) => this.title = subject.Length > 0 ? subject : TB("Mail without a subject");

    private void Close() => this.MudDialog.Cancel();

    /// <summary>
    /// Shows a mail.
    /// </summary>
    /// <param name="dialogService">The dialog service.</param>
    /// <param name="mailboxId">The id of the mailbox.</param>
    /// <param name="mailId">The id of the mail.</param>
    public static async Task OpenDialogAsync(IDialogService dialogService, string mailboxId, string mailId)
    {
        var dialogParameters = new DialogParameters<MailViewerDialog>
        {
            { x => x.MailboxId, mailboxId },
            { x => x.MailId, mailId },
        };

        var dialogReference = await dialogService.ShowAsync<MailViewerDialog>(TB("Mail"), dialogParameters, DialogOptions.FULLSCREEN);
        await dialogReference.Result;
    }
}