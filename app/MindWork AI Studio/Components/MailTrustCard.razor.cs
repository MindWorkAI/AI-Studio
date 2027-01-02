using AIStudio.AIOperations;
using AIStudio.Tools.Mail.Trust;
using AIStudio.Tools.PluginSystem;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows what is known about the warning signs of a mail, and offers to check it.
/// </summary>
/// <remarks>
/// What AI Studio found out by itself is as of now, while the reasons are those of the time when a model read the mail. So the
/// card keeps them apart. Whoever wrote the mail chose the names in it, and a model which read the mail wrote the reasons:
/// both are plain text here.
/// </remarks>
public partial class MailTrustCard : MSGComponentBase
{
    /// <summary>
    /// What is known about the mail, or null when nobody checked it.
    /// </summary>
    [Parameter]
    public MailTrustAssessment? Assessment { get; set; }

    /// <summary>
    /// Why the last check brought no rating, or empty.
    /// </summary>
    [Parameter]
    public string Notice { get; set; } = string.Empty;

    /// <summary>
    /// Who would receive the mail for a check, or null when there is nothing to check.
    /// </summary>
    [Parameter]
    public AIOperationProviderChoice? Recipient { get; set; }

    [Parameter]
    public bool IsChecking { get; set; }

    [Parameter]
    public EventCallback OnCheck { get; set; }

    [Parameter]
    public EventCallback OnClose { get; set; }

    private bool CanCheck => this.Recipient is not null;

    /// <summary>
    /// Names who receives the mail before the user asks for the check.
    /// </summary>
    private string DescribeRecipient() => this.Recipient is { HasProvider: true } recipient
        ? string.Format(T("For the check, AI Studio sends the mail to the model '{0}' of the provider '{1}'."), recipient.Provider.Model, recipient.Provider.InstanceName)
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

    /// <summary>
    /// One line of what AI Studio found out.
    /// </summary>
    /// <param name="Icon">The icon in front of the line.</param>
    /// <param name="Color">The color of the icon.</param>
    /// <param name="Text">What was found out, as plain text.</param>
    private readonly record struct Finding(string Icon, Color Color, string Text);
}