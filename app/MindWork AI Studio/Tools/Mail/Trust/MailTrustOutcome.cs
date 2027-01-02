namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// What came out of checking a mail for warning signs.
/// </summary>
/// <param name="Issue">Why no model rated the mail; NONE when one did.</param>
/// <param name="Assessment">What is known about the mail. Without a rating, it still holds what AI Studio found out by itself; null when AI Studio did not look at the mail at all.</param>
/// <param name="ProviderMessage">What the user may read about a failed request, or empty when there is nothing to tell.</param>
public sealed record MailTrustOutcome(MailTrustIssue Issue, MailTrustAssessment? Assessment, string ProviderMessage = "");