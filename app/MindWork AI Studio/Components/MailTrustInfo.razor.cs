using AIStudio.AIOperations;
using AIStudio.Tools.Mail.Trust;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows how clearly a mail shows warning signs of a fraud, and checks it once the user asks for that.
/// </summary>
/// <remarks>
/// A click only opens the card, which names who would receive the mail; the check starts with a second one. Whoever shows
/// this reads the known ratings, many at once in a list, and hears about a new one through Event.MAIL_TRUST_RATED. Give the
/// component the mail as its key, so that it never carries the outcome of one mail over to another.
/// </remarks>
public partial class MailTrustInfo : MSGComponentBase
{
    /// <summary>
    /// The mail.
    /// </summary>
    [Parameter]
    public SourceMailLocation Mail { get; set; }

    /// <summary>
    /// What is known about the mail since an earlier check, or null when there was none.
    /// </summary>
    [Parameter]
    public MailTrustAssessment? Assessment { get; set; }

    /// <summary>
    /// Gives the ID of the provider of the chat, which checks the mail unless the user picked another one for that. Null where there is no chat.
    /// </summary>
    [Parameter]
    public Func<string?>? ChatProviderIdFunc { get; set; }

    /// <summary>
    /// Whether the button has a label, rather than being an icon in a list.
    /// </summary>
    [Parameter]
    public bool ShowsLabel { get; set; }

    [Inject]
    private MailTrustService MailTrustService { get; init; } = null!;

    [Inject]
    private ILogger<MailTrustInfo> Logger { get; init; } = null!;

    private bool isCardOpen;

    private bool isChecking;

    /// <summary>
    /// Why the last check brought no rating, or empty.
    /// </summary>
    private string notice = string.Empty;

    /// <summary>
    /// The provider of the chat when the card opened, so that the mail goes to whom the card names.
    /// </summary>
    private string? chatProviderId;

    private AIOperationProviderChoice? recipient;

    private MailTrustAssessment? lastGivenAssessment;

    /// <summary>
    /// What the last check found out, until the parent knows something newer.
    /// </summary>
    private MailTrustAssessment? checkedAssessment;

    #region Overrides of ComponentBase

    protected override async Task OnParametersSetAsync()
    {
        if (!ReferenceEquals(this.Assessment, this.lastGivenAssessment))
        {
            this.lastGivenAssessment = this.Assessment;
            this.checkedAssessment = null;
            this.notice = string.Empty;
        }

        await base.OnParametersSetAsync();
    }

    #endregion

    /// <remarks>
    /// An earlier rating counts for more than the facts of a check which brought none.
    /// </remarks>
    private MailTrustAssessment? ShownAssessment => this.checkedAssessment is { Rating: not null } || this.Assessment is null ? this.checkedAssessment : this.Assessment;

    private MailTrustLevel? ShownLevel => this.ShownAssessment?.ShownLevel;

    private string Icon => this.ShownLevel?.Icon ?? AppIcons.MAIL_TRUST;

    private Color Color => this.ShownLevel?.Color ?? Color.Default;

    private string Description => this.ShownLevel is { } level ? string.Format(T("Check for warning signs: {0}"), level.Label) : T("Check this mail for warning signs of a fraud");

    private void ToggleCard()
    {
        this.isCardOpen = !this.isCardOpen;
        if (!this.isCardOpen || this.isChecking)
            return;

        this.chatProviderId = this.ChatProviderIdFunc?.Invoke();
        this.recipient = this.MailTrustService.FindMailbox(this.Mail.MailboxId) is { } mailbox ? this.MailTrustService.PreviewProvider(this.chatProviderId, mailbox) : null;
        this.notice = this.recipient is null ? MailTrustIssue.MAIL_NOT_FOUND.Explanation : string.Empty;
    }

    /// <remarks>
    /// Nobody can cancel the check: whoever closes the mail or leaves the chat meanwhile finds the rating there later on.
    /// </remarks>
    private async Task CheckAsync()
    {
        this.isChecking = true;
        this.notice = string.Empty;
        try
        {
            var outcome = await this.MailTrustService.CheckAsync(this.Mail, this.chatProviderId, usesKnownRating: false, parentScope: null, CancellationToken.None);
            this.checkedAssessment = outcome.Assessment;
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
}