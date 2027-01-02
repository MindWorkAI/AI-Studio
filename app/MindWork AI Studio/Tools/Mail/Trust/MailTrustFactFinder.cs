using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Web;

using MimeKit;

namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// Finds out about a mail what can be found without a model: who sent it, whether the user knows them, and where its links lead.
/// </summary>
/// <remarks>
/// Everything here works on what the index holds. AI Studio asks no server and opens no link.
/// </remarks>
public sealed partial class MailTrustFactFinder
{
    /// <summary>
    /// How many signals of one kind count, e.g., links to servers without a name. More of them say nothing new.
    /// </summary>
    private const int MAX_SIGNALS_PER_KIND = 3;

    private readonly MailRecord mail;
    private readonly HeaderList headers;
    private readonly MailboxKnowledge knowledge;
    private readonly IReadOnlyCollection<string> answerRecipients;
    private readonly List<MailTrustSignal> signals = [];

    private MailTrustFactFinder(MailRecord mail, HeaderList headers, MailboxKnowledge knowledge, IReadOnlyCollection<string> answerRecipients)
    {
        this.mail = mail;
        this.headers = headers;
        this.knowledge = knowledge;
        this.answerRecipients = answerRecipients;
    }

    private bool IsFromMailingList => !string.IsNullOrWhiteSpace(this.headers[HeaderId.ListId]);

    /// <summary>
    /// Finds out about a mail what can be found without a model.
    /// </summary>
    /// <param name="mail">The mail, as the index holds it.</param>
    /// <param name="headers">The header block of the mail.</param>
    /// <param name="knowledge">Whom the user of the mailbox knows.</param>
    /// <param name="answerRecipients">To whom the user sent answers to this very mail. They do not count as contacts, or an answer to a fraudster would make the fraudster one.</param>
    /// <returns>The facts.</returns>
    public static MailTrustFacts Find(MailRecord mail, HeaderList headers, MailboxKnowledge knowledge, IReadOnlyCollection<string> answerRecipients) =>
        new MailTrustFactFinder(mail, headers, knowledge, answerRecipients).Find();

    private MailTrustFacts Find()
    {
        var senders = this.AddressesOf(MailAddressRole.FROM);
        if (senders.Count > 1)
            this.Add(MailTrustSignalKind.SEVERAL_SENDERS, senders.Count.ToString(CultureInfo.InvariantCulture));

        foreach (var sender in senders)
        {
            this.CheckDomain(sender.Address);
            this.CheckName(sender);
        }

        var firstSender = senders.FirstOrDefault()?.Address ?? string.Empty;
        this.CheckReplyAddresses(firstSender);
        this.CheckReturnPath(firstSender);
        this.CheckLinks();
        this.CheckAttachments();

        // With several senders, nobody can tell whom the server confirmed:
        var authentication = senders.Count is 1
            ? MailAuthenticationReader.Read(this.headers, MailDomains.OfAddress(firstSender), this.knowledge.AuthenticationPattern)
            : MailAuthentication.UNKNOWN;

        return new(
            authentication.Authenticity,
            authentication.Results,
            this.knowledge.KnowsSentMails ? senders.Count is 1 && this.WroteTo(firstSender) : null,
            Math.Max(0, this.knowledge.CountReceivedFrom(firstSender) - 1),
            this.mail.EncryptionKind is not MailEncryptionKind.NONE,
            this.signals.OrderByDescending(signal => signal.Kind.Weight).ToList());
    }

    private void CheckDomain(string address)
    {
        var domain = MailDomains.OfAddress(address);
        if (domain.Length is 0)
            return;

        var appearance = DomainAppearance.Of(domain, this.knowledge.Characters);
        if (this.FindImitatedDomain(appearance) is { } imitatedDomain)
            this.Add(MailTrustSignalKind.DOMAIN_LOOKS_LIKE_KNOWN_ONE, appearance.Domain, imitatedDomain);
        else if (appearance.ImitatesLatin)
            this.Add(MailTrustSignalKind.DOMAIN_MIXES_SCRIPTS, appearance.Domain);
        else if (!this.IsKnown(appearance.Domain))
        {
            if (appearance.HasForeignLetters)
                this.Add(MailTrustSignalKind.DOMAIN_HAS_FOREIGN_LETTERS, appearance.Domain);

            if (this.knowledge.KnownDomains.FirstOrDefault(known => appearance.IsSimilarTo(known.Appearance)) is { } similarDomain)
                this.Add(MailTrustSignalKind.DOMAIN_IS_SIMILAR_TO_KNOWN_ONE, appearance.Domain, similarDomain.Appearance.Domain);
        }
    }

    private void CheckName(MailAddressRecord sender)
    {
        var organization = MailboxKnowledge.OrganizationOf(sender.Address);

        // Mailing lists write the address of the real sender into the name, next to their own address:
        if (!this.IsFromMailingList && MailAddress().Match(sender.DisplayName) is { Success: true } addressInName && !MailDomains.BelongTogether(MailDomains.OfAddress(addressInName.Value), organization))
            this.Add(MailTrustSignalKind.NAME_CONTAINS_OTHER_ADDRESS, addressInName.Value, sender.Address);

        if (this.WroteTo(sender.Address) || this.knowledge.FindAddressOf(sender.DisplayName) is not { } knownAddress)
            return;

        if (!string.Equals(MailboxKnowledge.OrganizationOf(knownAddress), organization, StringComparison.Ordinal))
            this.Add(MailTrustSignalKind.KNOWN_NAME_WITH_OTHER_ADDRESS, sender.Address, knownAddress);
    }

    private void CheckReplyAddresses(string sender)
    {
        var senderOrganization = MailboxKnowledge.OrganizationOf(sender);
        foreach (var replyAddress in this.AddressesOf(MailAddressRole.REPLY_TO))
        {
            var organization = MailboxKnowledge.OrganizationOf(replyAddress.Address);
            if (organization.Length is 0 || string.Equals(organization, senderOrganization, StringComparison.Ordinal))
                continue;

            this.CheckDomain(replyAddress.Address);

            // Mailing lists send answers to the list, and somebody the user writes to anyway is no stranger:
            if (!this.IsFromMailingList && !this.knowledge.IsOwnDomain(organization) && !this.WroteTo(replyAddress.Address))
                this.Add(MailTrustSignalKind.REPLY_GOES_TO_OTHER_DOMAIN, replyAddress.Address, sender);
        }
    }

    private void CheckReturnPath(string sender)
    {
        var returnPath = MailHeaders.ReadMailboxes(this.headers, HeaderId.ReturnPath).Select(MailHeaders.ReadAddress).FirstOrDefault() ?? string.Empty;
        var organization = MailboxKnowledge.OrganizationOf(returnPath);
        if (organization.Length > 0 && !string.Equals(organization, MailboxKnowledge.OrganizationOf(sender), StringComparison.Ordinal))
            this.Add(MailTrustSignalKind.OTHER_RETURN_PATH, organization);
    }

    private void CheckLinks()
    {
        var body = this.mail.Parts.FirstOrDefault(part => part.Kind is MailPartKind.BODY)?.Text ?? string.Empty;
        foreach (var link in MailLinkReader.Find(body))
        {
            if (link.NamedServer.Length > 0 && !MailDomains.BelongTogether(link.Server, link.NamedServer))
                this.Add(MailTrustSignalKind.LINK_NAMES_OTHER_SERVER, link.Server, link.NamedServer);

            if (IPAddress.TryParse(link.Server.Trim('[', ']'), out var ipAddress))
            {
                // Devices at home and in the office have no names either, e.g., a printer which reports an empty tray:
                if (!WebTargetGuard.IsNonPublicAddress(ipAddress))
                    this.Add(MailTrustSignalKind.LINK_TO_IP_ADDRESS, link.Server);

                continue;
            }

            var appearance = DomainAppearance.Of(link.Server, this.knowledge.Characters);
            if (this.FindImitatedDomain(appearance) is { } imitatedDomain)
                this.Add(MailTrustSignalKind.LINK_TO_IMITATED_DOMAIN, appearance.Domain, imitatedDomain);
            else if (appearance.ImitatesLatin)
                this.Add(MailTrustSignalKind.LINK_TO_IMITATED_DOMAIN, appearance.Domain);
            else if (appearance.HasForeignLetters && !this.IsKnown(appearance.Domain))
                this.Add(MailTrustSignalKind.DOMAIN_HAS_FOREIGN_LETTERS, appearance.Domain);
        }
    }

    private void CheckAttachments()
    {
        foreach (var attachment in this.mail.Parts.Where(part => part.Kind is MailPartKind.ATTACHMENT && RiskyAttachments.Contains(part.Name)))
            this.Add(MailTrustSignalKind.RISKY_ATTACHMENT, attachment.Name);
    }

    /// <summary>
    /// Finds the domain which another one imitates.
    /// </summary>
    /// <remarks>
    /// Two domains which look alike point at each other, so one of them has to be the real one. It is the one the user wrote
    /// to, however many mails came from the other one. Between two the user only heard from, it is the one with more mails;
    /// the checked mail is among those of its sender.
    /// </remarks>
    /// <returns>The imitated domain, or null when the domain imitates none.</returns>
    private string? FindImitatedDomain(DomainAppearance appearance)
    {
        var domain = appearance.Domain;
        if (this.IsKnown(domain))
            return null;

        var mails = this.knowledge.CountReceivedFromDomain(domain);
        return this.knowledge.KnownDomains
            .Where(known => known.IsOwn || known.WasWrittenTo || known.Mails >= mails)
            .FirstOrDefault(known => appearance.LooksLike(known.Appearance))?.Appearance.Domain;
    }

    /// <summary>
    /// Whether the user has an address at a domain, or wrote there other than in an answer to this mail.
    /// </summary>
    private bool IsKnown(string organization) => this.knowledge.IsOwnDomain(organization)
        || this.knowledge.CountSentToDomain(organization) > this.answerRecipients.Count(recipient => string.Equals(MailboxKnowledge.OrganizationOf(recipient), organization, StringComparison.Ordinal));

    private bool WroteTo(string address) => this.knowledge.CountSentTo(address) > this.answerRecipients.Count(recipient => string.Equals(recipient, address, StringComparison.OrdinalIgnoreCase));

    private IReadOnlyList<MailAddressRecord> AddressesOf(MailAddressRole role) => this.mail.Addresses.Where(address => address.Role == role).ToList();

    private void Add(MailTrustSignalKind kind, string subject, string reference = "")
    {
        var signal = new MailTrustSignal(kind, subject, reference);
        if (!this.signals.Contains(signal) && this.signals.Count(other => other.Kind == kind) < MAX_SIGNALS_PER_KIND)
            this.signals.Add(signal);
    }

    [GeneratedRegex(@"[\p{L}\p{N}._%+-]+@[\p{L}\p{N}-]+(?:\.[\p{L}\p{N}-]+)+")]
    private static partial Regex MailAddress();
}