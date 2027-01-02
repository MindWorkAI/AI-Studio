using AIStudio.Tools.Mail;
using AIStudio.Tools.Mail.Trust;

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
    /// Where the mail is, so that the user can check it for warning signs of a fraud, or null to leave that out.
    /// </summary>
    [Parameter]
    public SourceMailLocation? Location { get; set; }

    /// <summary>
    /// Gives the ID of the provider of the chat, which checks the mail for warning signs unless the user picked another one for that. Null where there is no chat.
    /// </summary>
    [Parameter]
    public Func<string?>? ChatProviderIdFunc { get; set; }

    /// <summary>
    /// Tells the subject of the mail once it is known, empty when the mail has none.
    /// </summary>
    [Parameter]
    public EventCallback<string> OnSubjectRead { get; set; }

    [Inject]
    private MailTrustService MailTrustService { get; init; } = null!;

    [Inject]
    private ILogger<MailViewer> Logger { get; init; } = null!;

    /// <summary>
    /// Stops loading once the user closes the viewer.
    /// </summary>
    private readonly CancellationTokenSource closing = new();

    private CancellationToken closingToken;

    private MailView? mail;

    /// <summary>
    /// What is known about the warning signs of the mail, or null when nobody checked it.
    /// </summary>
    private MailTrustAssessment? assessment;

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

    /// <summary>
    /// The text together with the images the user asked for, or null without any.
    /// </summary>
    private string? textWithImages;

    #region Overrides of ComponentBase

    protected override async Task OnInitializedAsync()
    {
        // Taken before the first await: Blazor may dispose the component meanwhile, see "Loops of a component" in app/AGENTS.md:
        this.closingToken = this.closing.Token;
        await base.OnInitializedAsync();
        this.ApplyFilters([], [ Event.MAIL_TRUST_RATED ]);
        await Task.WhenAll(this.ReadAssessmentAsync(), this.LoadAsync());
    }

    #endregion

    #region Overrides of MSGComponentBase

    protected override async Task ProcessIncomingMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data) where T : default
    {
        if (triggeredEvent is not Event.MAIL_TRUST_RATED || data is not SourceMailLocation ratedMail || ratedMail != this.Location)
            return;

        await this.ReadAssessmentAsync();
    }

    protected override void DisposeResources()
    {
        this.closing.Cancel();
        this.closing.Dispose();
        base.DisposeResources();
    }

    #endregion

    private async Task ReadAssessmentAsync()
    {
        if (this.Location is not { } location)
            return;

        try
        {
            this.assessment = (await this.MailTrustService.ReadKnownAsync([location], this.closingToken)).GetValueOrDefault(location);
            this.StateHasChanged();
        }
        catch (Exception) when (this.closingToken.IsCancellationRequested)
        {
            // The user closed the viewer.
        }
        catch (Exception exception)
        {
            this.Logger.LogWarning(exception, "Could not read the rating of the mail in the viewer.");
        }
    }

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
                this.ShowNotice(result.Explanation, result.MayWorkLater);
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

    /// <remarks>
    /// The text of a mail with images holds megabytes of them, so it is put together beside the thread which renders the window.
    /// </remarks>
    private async Task ShowImagesAsync(IReadOnlyDictionary<string, string> shownImages) => this.textWithImages = shownImages.Count > 0 && this.mail?.HtmlBody is { } htmlBody
        ? await Task.Run(() => MailHtmlConverter.ToMarkdown(htmlBody, shownImages, static text => ContentViewer.CutAtLineBreak(text, CHARACTER_LIMIT, out _)), this.closingToken)
        : null;

    private string DescribeCut(int cutOffCharacters) => string.Format(TA("This mail is very long, so you see only its beginning. The remaining {0} characters are missing here."), cutOffCharacters.CompactCount());
}