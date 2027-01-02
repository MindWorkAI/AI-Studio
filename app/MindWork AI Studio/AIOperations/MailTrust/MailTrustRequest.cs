using AIStudio.Provider;
using AIStudio.Tools.Mail.Trust;

namespace AIStudio.AIOperations.MailTrust;

/// <summary>
/// A mail for a model to rate by its warning signs.
/// </summary>
/// <param name="Facts">What AI Studio found out about the mail by itself, filtered for prompt injections.</param>
/// <param name="Mail">What the model learns about the mail, filtered as well.</param>
/// <param name="Language">The language in which the model gives its reasons, by its English name or its own one.</param>
/// <param name="RequiredConfidence">The confidence which the mailbox demands of every provider that sees its mails.</param>
public sealed record MailTrustRequest(MailTrustFacts Facts, RatedMail Mail, string Language, ConfidenceLevel RequiredConfidence);