using AIStudio.AIOperations;
using AIStudio.Components;
using AIStudio.Tools.Mail.Trust;
using AIStudio.Tools.PluginSystem;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Dialogs;

/// <summary>
/// Shows what is known about the warning signs of a mail, and checks it once the user asks for that.
/// </summary>
/// <remarks>
/// The dialog names who would receive the mail before anything is sent. What AI Studio found out by itself is as of now,
/// while the reasons are those of the time when a model read the mail. So the dialog keeps them apart. Whoever wrote the
/// mail chose the names in it, and a model which read the mail wrote the reasons: both are plain text here.
/// </remarks>
public partial class MailTrustDialog : MSGComponentBase
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(MailTrustDialog).Namespace, nameof(MailTrustDialog));

    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = null!;

    /// <summary>
    /// The mail.
    /// </summary>
    [Parameter]
    public SourceMailLocation Mail { get; set; }

    /// <summary>
    /// What is known about the mail, or null when nobody checked it.
    /// </summary>
    [Parameter]
    public MailTrustAssessment? Assessment { get; set; }

    /// <summary>
    /// The ID of the provider of the chat, which checks the mail unless the user picked another one for that. Null where there is no chat.
    /// </summary>
    [Parameter]
    public string? ChatProviderId { get; set; }

    /// <summary>
    /// A check of the mail which still runs, because the user closed the dialog meanwhile, or null without one.
    /// </summary>
    [Parameter]
    public Task<MailTrustOutcome>? RunningCheck { get; set; }

    /// <summary>
    /// Hands over each check the user starts, which goes on when they close the dialog.
    /// </summary>
    [Parameter]
    public Action<Task<MailTrustOutcome>>? OnCheckStarted { get; set; }

    [Inject]
    private MailTrustService MailTrustService { get; init; } = null!;

    [Inject]
    private ILogger<MailTrustDialog> Logger { get; init; } = null!;

    private MailTrustAssessment? assessment;

    private bool isChecking;

    /// <summary>
    /// Why the last check brought no rating, or empty.
    /// </summary>
    private string notice = string.Empty;

    /// <summary>
    /// Who would receive the mail for a check, or null when there is nothing to check.
    /// </summary>
    private AIOperationProviderChoice? recipient;

    #region Overrides of ComponentBase

    protected override async Task OnInitializedAsync()
    {
        this.assessment = this.Assessment;
        this.recipient = this.MailTrustService.FindMailbox(this.Mail.MailboxId) is { } mailbox ? this.MailTrustService.PreviewProvider(this.ChatProviderId, mailbox) : null;
        this.notice = this.recipient is null ? MailTrustIssue.MAIL_NOT_FOUND.Explanation : string.Empty;

        await base.OnInitializedAsync();
        if (this.RunningCheck is not null)
            await this.FollowAsync(this.RunningCheck);
    }

    #endregion

    private bool CanCheck => this.recipient is not null;

    /// <remarks>
    /// Nobody can cancel the check: whoever closes the dialog, the mail, or the chat meanwhile finds the rating there later on.
    /// </remarks>
    private async Task CheckAsync()
    {
        var check = this.MailTrustService.CheckAsync(this.Mail, this.ChatProviderId, usesKnownRating: false, parentScope: null, CancellationToken.None);
        this.OnCheckStarted?.Invoke(check);
        await this.FollowAsync(check);
    }

    /// <summary>
    /// Shows that a check runs, and then what came out of it.
    /// </summary>
    private async Task FollowAsync(Task<MailTrustOutcome> check)
    {
        this.isChecking = true;
        this.notice = string.Empty;
        try
        {
            var outcome = await check;
            this.assessment = MailTrustAssessment.Prefer(outcome.Assessment, this.assessment);
            this.notice = outcome.ProviderMessage.Length > 0 ? $"{outcome.Issue.Explanation} {outcome.ProviderMessage}" : outcome.Issue.Explanation;

            // Asking again would change nothing:
            if (outcome.Issue is MailTrustIssue.OWN_MAIL or MailTrustIssue.MAIL_NOT_FOUND)
                this.recipient = null;
        }
        catch (Exception exception)
        {
            this.Logger.LogError(exception, "Failed to check a mail for warning signs.");
            this.notice = T("AI Studio could not check the mail because of an unexpected error. The log file has the details.");
        }
        finally
        {
            this.isChecking = false;
        }
    }

    /// <summary>
    /// Names who receives the mail before the user asks for the check.
    /// </summary>
    private string DescribeRecipient() => this.recipient is { HasProvider: true } choice
        ? string.Format(T("For the check, AI Studio sends the mail to the model '{0}' of the provider '{1}'."), choice.Provider.Model, choice.Provider.InstanceName)
        : TA("None of your AI models may read this mail: a model has to reach the confidence level of the mailbox and the one of the AI task for warning signs, which you find in the app settings. So AI Studio checks only the sender, the links, and the attachments, and sends the mail nowhere.");

    private IEnumerable<Finding> GetFindings(MailTrustFacts facts)
    {
        foreach (var warning in facts.Warnings)
            yield return new(AppIcons.WARNING, Color.Warning, warning.Explanation);

        var authenticity = facts.Authenticity;
        yield return new(authenticity.Icon, authenticity.Color, authenticity is MailAuthenticity.FAILED && facts.AuthenticationResults.Length > 0 ? $"{authenticity.Explanation} ({facts.AuthenticationResults})" : authenticity.Explanation);

        yield return facts.WroteToSender switch
        {
            true => new(AppIcons.SUCCESS, Color.Success, TA("You wrote to the sender before.")),
            false => new(AppIcons.UNKNOWN, Color.Default, TA("In this mailbox, AI Studio finds no mail from you to the sender, apart from answers to this very mail.")),
            null => new(AppIcons.UNKNOWN, Color.Default, TA("AI Studio cannot tell whether you wrote to the sender before, since it has no sent mails of this mailbox.")),
        };

        if (facts.IsEncrypted)
            yield return new(AppIcons.MAIL_ENCRYPTED, Color.Default, T("The mail is encrypted, so nobody could check its text, its links, and its attachments."));
    }

    private string DescribeOrigin(MailTrustRating rating) => string.Format(T("Rated on {0} by the model '{1}' of the provider '{2}'"), rating.RatedAtUtc.ToLocalTime().ToString("g", I18N.I.Culture), rating.ModelName, rating.ProviderName);

    private void Close() => this.MudDialog.Cancel();

    /// <summary>
    /// Shows what is known about a mail, and lets the user check it.
    /// </summary>
    /// <param name="dialogService">The dialog service.</param>
    /// <param name="mail">The mail.</param>
    /// <param name="assessment">What is known about the mail, or null when nobody checked it.</param>
    /// <param name="chatProviderId">The ID of the provider of the chat, see ChatProviderId, or null where there is no chat.</param>
    /// <param name="runningCheck">A check of the mail which still runs, or null without one.</param>
    /// <param name="onCheckStarted">Receives each check the user starts.</param>
    public static async Task OpenDialogAsync(IDialogService dialogService, SourceMailLocation mail, MailTrustAssessment? assessment, string? chatProviderId, Task<MailTrustOutcome>? runningCheck, Action<Task<MailTrustOutcome>> onCheckStarted)
    {
        var dialogParameters = new DialogParameters<MailTrustDialog>
        {
            { x => x.Mail, mail },
            { x => x.Assessment, assessment },
            { x => x.ChatProviderId, chatProviderId },
            { x => x.RunningCheck, runningCheck },
            { x => x.OnCheckStarted, onCheckStarted },
        };

        var dialogReference = await dialogService.ShowAsync<MailTrustDialog>(TB("Warning signs of a fraud"), dialogParameters, DialogOptions.FULLSCREEN);
        await dialogReference.Result;
    }

    /// <summary>
    /// One line of what AI Studio found out.
    /// </summary>
    /// <param name="Icon">The icon in front of the line.</param>
    /// <param name="Color">The color of the icon.</param>
    /// <param name="Text">What was found out, as plain text.</param>
    private readonly record struct Finding(string Icon, Color Color, string Text);
}