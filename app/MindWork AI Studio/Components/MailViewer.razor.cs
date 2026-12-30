using AIStudio.Tools.Mail;
using AIStudio.Tools.Services.Indexing;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows a mail the way it is on its server, and until it arrives, or when it cannot, the way the last sync left it.
/// </summary>
/// <remarks>
/// Reading the mail does not mark it as read, see ServerMailReader. What the user sees here never
/// reaches a model, so it did not pass the prompt injection filter.
/// </remarks>
public partial class MailViewer : MSGComponentBase
{
    /// <summary>
    /// How many characters of the text we show at most, since the browser gets slow with much more.
    /// Hardly any mail comes close.
    /// </summary>
    private const int CHARACTER_LIMIT = 200_000;

    /// <summary>
    /// Loads the mail.
    /// </summary>
    [Parameter]
    public MailViewLoader Loader { get; set; } = null!;

    /// <summary>
    /// Tells the subject of the mail once it is known, empty when the mail has none.
    /// </summary>
    [Parameter]
    public EventCallback<string> OnSubjectRead { get; set; }

    [Inject]
    private ILogger<MailViewer> Logger { get; init; } = null!;

    /// <summary>
    /// Stops loading once the user closes the viewer.
    /// </summary>
    private readonly CancellationTokenSource closing = new();

    private CancellationToken closingToken;

    private MailView? mail;

    /// <summary>
    /// What AI Studio does right now, empty when it is done.
    /// </summary>
    private string progress = string.Empty;

    /// <summary>
    /// Why the mail does not come from its server, empty when it does.
    /// </summary>
    private string notice = string.Empty;

    private bool canTryAgain;

    /// <summary>
    /// Why there is no text to show, empty when there is one.
    /// </summary>
    private string missingText = string.Empty;

    #region Overrides of ComponentBase

    protected override async Task OnInitializedAsync()
    {
        // Taken before the first await: Blazor may dispose the component meanwhile, see "Loops of a component" in app/AGENTS.md:
        this.closingToken = this.closing.Token;
        await base.OnInitializedAsync();
        await this.LoadAsync();
    }

    #endregion

    #region Overrides of MSGComponentBase

    protected override void DisposeResources()
    {
        this.closing.Cancel();
        this.closing.Dispose();
        base.DisposeResources();
    }

    #endregion

    /// <remarks>
    /// Reading a mail may mean converting megabytes of HTML, so all of it runs beside the thread which renders the window.
    /// </remarks>
    private async Task LoadAsync()
    {
        this.notice = string.Empty;
        this.canTryAgain = false;
        this.progress = T("AI Studio is getting the mail from its server.");

        try
        {
            if (this.mail is null && await Task.Run(() => this.Loader.LoadFromIndexAsync(this.closingToken), this.closingToken) is { } storedMail)
            {
                this.progress = TA("You see the mail as the last sync left it. AI Studio is getting the current one from its server.");
                await this.ShowAsync(storedMail);
                this.StateHasChanged();
            }

            var result = await Task.Run(() => this.Loader.LoadFromServerAsync(this.ReportSearchAsync, this.closingToken), this.closingToken);
            if (result.Value is { } currentMail)
                await this.ShowAsync(currentMail);
            else
                this.ShowNotice(this.DescribeFailure(result), result is { Outcome: MailSearchOutcome.NOT_SEARCHED, LeaseStatus: not (MailboxLeaseStatus.SERVER_NOT_ALLOWED or MailboxLeaseStatus.SIGN_IN_REFUSED or MailboxLeaseStatus.PASSWORD_UNREADABLE) });
        }
        catch (OperationCanceledException) when (this.closingToken.IsCancellationRequested)
        {
            // The user closed the viewer.
        }
        catch (Exception exception)
        {
            this.Logger.LogError(exception, "Failed to load a mail for the viewer.");
            this.ShowNotice(T("AI Studio could not read the mail because of an unexpected error. The log file has the details."), true);
        }

        this.progress = string.Empty;
    }

    private Task ReportSearchAsync() => this.InvokeAsync(() =>
    {
        this.progress = TA("The mail is no longer where the last sync found it. AI Studio is syncing the mailbox to look for it, which may take a few minutes. You can close this dialog at any time.");
        this.StateHasChanged();
    });

    private async Task ShowAsync(MailView loadedMail)
    {
        this.mail = loadedMail;
        this.missingText = loadedMail switch
        {
            { EncryptionKind: not MailEncryptionKind.NONE } => loadedMail.EncryptionKind.Explanation,
            { IsTextTooLarge: true } => TA("The text of this mail is too large for AI Studio. To read the mail, please open it in your mail program."),
            { Body.Length: 0 } => T("This mail has no text."),

            _ => string.Empty,
        };

        await this.OnSubjectRead.InvokeAsync(loadedMail.Subject);
    }

    private void ShowNotice(string reason, bool offersToTryAgain)
    {
        this.notice = this.mail is null ? reason : $"{reason} {TA("You see the mail as the last sync left it.")}";
        this.canTryAgain = offersToTryAgain;
    }

    private string DescribeFailure(MailServerResult<MailView> result) => result switch
    {
        { Outcome: MailSearchOutcome.NOT_FOUND } => T("AI Studio cannot find the mail on the server anymore. Presumably, somebody deleted it or moved it into a folder which AI Studio does not sync, or it is older than the period of the mailbox."),
        { Outcome: MailSearchOutcome.NOT_FOUND_WITHOUT_SYNC } => T("The mail is no longer where the last sync found it. AI Studio cannot look for it in the other folders right now, for example, because the updates of the mailbox are paused."),
        { LeaseStatus: MailboxLeaseStatus.SERVER_NOT_ALLOWED } => MailboxConnectionFailure.SERVER_NOT_ALLOWED.Description,
        { LeaseStatus: MailboxLeaseStatus.SIGN_IN_REFUSED } => TA("The mail server refused to sign you in. Presumably your password changed. AI Studio does not try again on its own, so that your account is not locked. Please enter your current password in the settings of the mailbox."),
        { LeaseStatus: MailboxLeaseStatus.PASSWORD_UNREADABLE } => TA("The password of the mailbox could not be read from the operating system. Please enter it again in the settings of the mailbox."),
        { LeaseStatus: MailboxLeaseStatus.CONNECTION_FAILED, Failure: { } failure } => failure.Description,
        { LeaseStatus: MailboxLeaseStatus.TIMED_OUT } => T("The mail server took too long to answer."),

        _ => T("AI Studio cannot reach the mailbox right now."),
    };

    private string DescribeCut(int cutOffCharacters) => string.Format(TA("This mail is very long, so you see only its beginning. The remaining {0} characters are missing here."), cutOffCharacters.CompactCount());
}