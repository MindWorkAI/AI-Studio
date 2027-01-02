namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// What AI Studio found out about a mail by itself, without a model.
/// </summary>
/// <remarks>
/// AI Studio works this out anew every time, since it changes as soon as the user writes to somebody.
/// </remarks>
/// <param name="Authenticity">Whether the server confirmed the domain of the sender.</param>
/// <param name="AuthenticationResults">What the server found in detail, e.g., "spf=pass, dmarc=fail", or empty when AI Studio does not rely on it.</param>
/// <param name="WroteToSender">Whether the user wrote to the sender before, or null when the index holds no sent mails. An answer to this very mail does not count.</param>
/// <param name="OtherMailsFromSender">How many other mails from the sender the index holds.</param>
/// <param name="IsEncrypted">Whether AI Studio cannot read the content, so that nobody checked the links and attachments.</param>
/// <param name="Signals">What AI Studio noticed, the strongest first.</param>
public sealed record MailTrustFacts(MailAuthenticity Authenticity, string AuthenticationResults, bool? WroteToSender, long OtherMailsFromSender, bool IsEncrypted, IReadOnlyList<MailTrustSignal> Signals)
{
    /// <summary>
    /// The signals which the user sees as well, i.e., all but the mere hints.
    /// </summary>
    public IEnumerable<MailTrustSignal> Warnings => this.Signals.Where(signal => signal.Kind.Weight is not MailTrustSignalWeight.HINT);
}