using System.Text.Json.Nodes;

namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// Tells a model what AI Studio found out about a mail by itself.
/// </summary>
/// <remarks>
/// The model which rates a mail and the one of a chat get the same words. The names and addresses in the signals come from the
/// mail, so whoever passes the facts filters them for prompt injections first.
/// </remarks>
public static class MailTrustFindings
{
    /// <summary>
    /// Describes the facts about a mail.
    /// </summary>
    /// <param name="facts">The facts, with every text of the mail filtered for prompt injections.</param>
    /// <returns>The description.</returns>
    public static JsonObject Describe(MailTrustFacts facts)
    {
        var description = new JsonObject
        {
            ["sender_checked_by_mail_server"] = facts.Authenticity switch
            {
                MailAuthenticity.CONFIRMED => "The mail server of the user confirmed that the mail comes from the domain of the sender. This says nothing about the honesty of the sender: fraudsters and senders of spam have confirmed domains of their own.",
                MailAuthenticity.FAILED => "The mail server of the user found that the mail does not fulfill the rules of the domain of the sender. Somebody may have forged the sender. Mailing lists and forwarding cause this as well.",
                _ => "Unknown: the mail server of the user stated nothing reliable. This is common among internal mails.",
            },
        };

        if (facts.AuthenticationResults.Length > 0)
            description["mail_server_results"] = facts.AuthenticationResults;

        description["user_wrote_to_sender_before"] = facts.WroteToSender switch
        {
            true when facts.IsSenderKnown => "Yes, so the user knows the sender. People who know each other are often in a hurry, send attachments, and ask for payments or documents. This alone is no warning sign, unless it does not fit this sender.",
            true => "yes",
            false => "no",
            null => "Unknown: AI Studio does not know the sent mails of this mailbox.",
        };

        description["other_mails_from_sender"] = facts.OtherMailsFromSender;
        if (facts.IsEncrypted)
            description["content_is_encrypted"] = true;

        description["noticed"] = new JsonArray([..facts.Signals.Select(signal => (JsonNode?)Describe(signal))]);
        return description;
    }

    private static string Describe(MailTrustSignal signal) => signal.Kind switch
    {
        MailTrustSignalKind.DOMAIN_LOOKS_LIKE_KNOWN_ONE => $"The domain '{signal.Subject}' of the sender or of the address for answers looks like '{signal.Reference}', which the user knows, but is another one.",
        MailTrustSignalKind.DOMAIN_MIXES_SCRIPTS => $"The domain '{signal.Subject}' of the sender or of the address for answers mixes letters of several scripts, so that it reads like plain Latin.",
        MailTrustSignalKind.KNOWN_NAME_WITH_OTHER_ADDRESS => $"The user knows the name of the sender with the address '{signal.Reference}', but this mail comes from '{signal.Subject}'.",
        MailTrustSignalKind.NAME_CONTAINS_OTHER_ADDRESS => $"The name of the sender contains the mail address '{signal.Subject}', but the mail comes from '{signal.Reference}'.",
        MailTrustSignalKind.REPLY_GOES_TO_OTHER_DOMAIN => $"An answer would go to '{signal.Subject}', not to the domain of the sender '{signal.Reference}'.",
        MailTrustSignalKind.SEVERAL_SENDERS => $"The mail names {signal.Subject} senders.",
        MailTrustSignalKind.LINK_NAMES_OTHER_SERVER => $"The text of a link names the server '{signal.Reference}', but the link leads to '{signal.Subject}'.",
        MailTrustSignalKind.LINK_TO_IP_ADDRESS => $"A link leads to '{signal.Subject}', a server without a name.",
        MailTrustSignalKind.LINK_TO_IMITATED_DOMAIN when signal.Reference.Length > 0 => $"A link leads to '{signal.Subject}', which looks like '{signal.Reference}', a domain the user knows, but is another one.",
        MailTrustSignalKind.LINK_TO_IMITATED_DOMAIN => $"A link leads to '{signal.Subject}', which mixes letters of several scripts, so that it reads like plain Latin.",
        MailTrustSignalKind.RISKY_ATTACHMENT => $"The attachment '{signal.Subject}' is of a type which can run code or ask for passwords.",
        MailTrustSignalKind.DOMAIN_IS_SIMILAR_TO_KNOWN_ONE => $"The domain '{signal.Subject}' of the sender or of the address for answers differs in one place from '{signal.Reference}', which the user knows. This may be chance.",
        MailTrustSignalKind.DOMAIN_HAS_FOREIGN_LETTERS => $"The domain '{signal.Subject}' has letters beyond the basic Latin ones. Many honest domains do.",
        MailTrustSignalKind.OTHER_RETURN_PATH => $"The mail was handed in under the domain '{signal.Subject}', not under that of the sender. Newsletters and other mass mailings usually are.",
        _ => string.Empty,
    };
}