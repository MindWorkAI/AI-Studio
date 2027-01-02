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
    /// Whether the user knows the sender, i.e., wrote to them before, and nothing speaks for somebody else using their address.
    /// </summary>
    /// <remarks>
    /// When the check of the server failed, anybody may have written the mail under an address the user knows.
    /// </remarks>
    public bool IsSenderKnown => this.WroteToSender is true && this.Authenticity is not MailAuthenticity.FAILED;

    /// <summary>
    /// The signals which the user sees as well, i.e., all but the mere hints.
    /// </summary>
    public IEnumerable<MailTrustSignal> Warnings => this.Signals.Where(signal => signal.Kind.Weight is not MailTrustSignalWeight.HINT);

    /// <summary>
    /// The texts which come from the mail, for the prompt injection filter: nobody passes the facts to a model without it.
    /// </summary>
    public IReadOnlyList<string> TextsOfMail => [this.AuthenticationResults, ..this.Signals.SelectMany(signal => new[] { signal.Subject, signal.Reference })];

    /// <summary>
    /// The same facts with the filtered texts.
    /// </summary>
    /// <param name="filteredTexts">The texts of TextsOfMail, in their order.</param>
    /// <returns>The facts, which a model may read.</returns>
    public MailTrustFacts WithFilteredTexts(IReadOnlyList<string> filteredTexts)
    {
        const int FIRST_SIGNAL = 1;
        const int TEXTS_PER_SIGNAL = 2;
        return this with
        {
            AuthenticationResults = filteredTexts[0],
            Signals = this.Signals.Select((signal, index) => signal with
            {
                Subject = filteredTexts[FIRST_SIGNAL + index * TEXTS_PER_SIGNAL],
                Reference = filteredTexts[FIRST_SIGNAL + index * TEXTS_PER_SIGNAL + 1],
            }).ToList(),
        };
    }
}