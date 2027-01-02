using AIStudio.Dialogs;
using AIStudio.Tools.Mail.Trust;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows how clearly a mail shows warning signs of a fraud, and opens the dialog which has the details and checks the mail.
/// </summary>
/// <remarks>
/// A click only opens the dialog, which names who would receive the mail; the check starts with a second one. Whoever shows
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
    private IDialogService DialogService { get; init; } = null!;

    /// <summary>
    /// The last check the user started here, until the parent knows something newer. It goes on when the user closes the dialog.
    /// </summary>
    private Task<MailTrustOutcome>? lastCheck;

    private MailTrustAssessment? lastGivenAssessment;

    #region Overrides of ComponentBase

    protected override async Task OnParametersSetAsync()
    {
        if (!ReferenceEquals(this.Assessment, this.lastGivenAssessment))
        {
            this.lastGivenAssessment = this.Assessment;
            if (!this.IsChecking)
                this.lastCheck = null;
        }

        await base.OnParametersSetAsync();
    }

    #endregion

    private bool IsChecking => this.lastCheck is { IsCompleted: false };

    private MailTrustAssessment? ShownAssessment => MailTrustAssessment.Prefer(this.lastCheck is { IsCompletedSuccessfully: true } check ? check.Result.Assessment : null, this.Assessment);

    private MailTrustLevel? ShownLevel => this.ShownAssessment?.ShownLevel;

    private string Icon => this.ShownLevel?.Icon ?? AppIcons.MAIL_TRUST;

    private Color Color => this.ShownLevel?.Color ?? Color.Default;

    private string Description => this.ShownLevel is { } level ? string.Format(T("Check for warning signs: {0}"), level.Label) : T("Check this mail for warning signs of a fraud");

    private async Task OpenDialogAsync()
    {
        await MailTrustDialog.OpenDialogAsync(this.DialogService, this.Mail, this.ShownAssessment, this.ChatProviderIdFunc?.Invoke(), this.IsChecking ? this.lastCheck : null, startedCheck => this.lastCheck = startedCheck);

        // Blazor renders again once this method ends, and the user may have closed the dialog while the check still runs:
        if (this.lastCheck is { } check)
            await Task.WhenAny(check);
    }
}