namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// How the mail server of a mailbox signs its results about the senders, learned from the mails of that mailbox.
/// </summary>
/// <remarks>
/// Anybody can write an Authentication-Results header into the mail they send. Only the one which the own server added
/// counts, and that server puts it on top. A mail without one, however, would then show the header of its sender on top. So
/// AI Studio relies on the topmost header only when it is signed the way the topmost ones of the mailbox usually are.<br/><br/>
/// Microsoft writes the header without any name of its server. Then, the missing name is the pattern.
/// </remarks>
/// <param name="Identifier">The name of the server without its first part, or empty when the server states none.</param>
public sealed record MailAuthenticationPattern(string Identifier)
{
    /// <summary>
    /// How many of the newest mails from other domains AI Studio learns from.
    /// </summary>
    public const int MAX_MAILS_TO_LEARN_FROM = 200;

    private const int MIN_MATCHING_MAILS = 10;
    private const double MIN_MATCHING_SHARE = 0.8;

    /// <summary>
    /// Learns how the server of a mailbox signs its results.
    /// </summary>
    /// <param name="identifiers">The identifier of the topmost header of each mail, see IdentifierOf; null for a mail without such a header.</param>
    /// <returns>The pattern, or null when the mails show none.</returns>
    public static MailAuthenticationPattern? Learn(IReadOnlyCollection<string?> identifiers)
    {
        var mostCommon = identifiers.OfType<string>().GroupBy(identifier => identifier, StringComparer.Ordinal).MaxBy(group => group.Count());
        return mostCommon is not null && mostCommon.Count() is var count && count >= MIN_MATCHING_MAILS && count >= identifiers.Count * MIN_MATCHING_SHARE
            ? new(mostCommon.Key)
            : null;
    }

    /// <summary>
    /// Brings the name of a server into the form in which it is compared.
    /// </summary>
    /// <remarks>
    /// A provider runs many servers, such as mx01.example.org and mx02.example.org, so the first part does not count.
    /// </remarks>
    /// <param name="serverName">The name which the header states, or null when it states none.</param>
    /// <returns>The identifier, or an empty text when the header states no name.</returns>
    public static string IdentifierOf(string? serverName)
    {
        var name = (serverName ?? string.Empty).Trim().TrimEnd('.').ToLowerInvariant();
        return name.Count(character => character is '.') > 1 ? name[(name.IndexOf('.') + 1)..] : name;
    }
}