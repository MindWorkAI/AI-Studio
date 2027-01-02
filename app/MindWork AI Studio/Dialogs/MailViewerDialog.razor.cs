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
    /// The mail.
    /// </summary>
    [Parameter]
    public SourceMailLocation Mail { get; set; }

    /// <summary>
    /// Gives the ID of the provider of the chat, which checks the mail for warning signs unless the user picked another one for that. Null where there is no chat.
    /// </summary>
    [Parameter]
    public Func<string?>? ChatProviderIdFunc { get; set; }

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
        this.loader = indexStore.IsAvailable ? new(this.DataSourceEmbeddingService, indexStore, this.Mail.MailboxId, this.Mail.MailId) : null;
    }

    private void ShowSubject(string subject) => this.title = subject.Length > 0 ? subject : TB("Mail without a subject");

    private void Close() => this.MudDialog.Cancel();

    /// <summary>
    /// Shows a mail.
    /// </summary>
    /// <param name="dialogService">The dialog service.</param>
    /// <param name="mail">The mail.</param>
    /// <param name="chatProviderIdFunc">Gives the ID of the provider of the chat, see ChatProviderIdFunc, or null where there is no chat.</param>
    public static async Task OpenDialogAsync(IDialogService dialogService, SourceMailLocation mail, Func<string?>? chatProviderIdFunc = null)
    {
        var dialogParameters = new DialogParameters<MailViewerDialog>
        {
            { x => x.Mail, mail },
            { x => x.ChatProviderIdFunc, chatProviderIdFunc },
        };

        var dialogReference = await dialogService.ShowAsync<MailViewerDialog>(TB("Mail"), dialogParameters, DialogOptions.FULLSCREEN);
        await dialogReference.Result;
    }
}