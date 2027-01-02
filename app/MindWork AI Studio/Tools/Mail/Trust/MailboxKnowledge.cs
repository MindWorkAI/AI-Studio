using System.Collections.Frozen;

namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// Whom the user of a mailbox knows, going by the mails of that mailbox alone.
/// </summary>
/// <remarks>
/// AI Studio works this out from the index whenever it checks a mail, and keeps no list of its own. It therefore knows only
/// whom the user wrote to, or heard from, within the time the mailbox reaches back. What one mailbox knows never reaches
/// another one.
/// </remarks>
public sealed class MailboxKnowledge
{
    /// <summary>
    /// From how many mails on a domain is known, although the user never wrote there.
    /// </summary>
    private const long MIN_MAILS_OF_A_KNOWN_DOMAIN = 5;

    private readonly FrozenDictionary<string, long> sentToByAddress;
    private readonly FrozenDictionary<string, long> sentToByDomain;
    private readonly FrozenDictionary<string, long> receivedByAddress;
    private readonly FrozenDictionary<string, long> receivedByDomain;
    private readonly FrozenSet<string> ownDomains;
    private readonly FrozenDictionary<string, string> addressByName;

    /// <summary>
    /// Works out whom the user knows.
    /// </summary>
    /// <param name="uses">How often each address appears in the mails of the mailbox.</param>
    /// <param name="knowsSentMails">Whether the index holds the sent mails at all. Without them, nobody can tell whom the user wrote to.</param>
    /// <param name="username">The name with which the user signs in, which often is their address.</param>
    /// <param name="authenticationPattern">How the server signs its results about senders, or null when nobody knows.</param>
    /// <param name="characters">The characters which look alike.</param>
    public MailboxKnowledge(IReadOnlyCollection<MailAddressUse> uses, bool knowsSentMails, string username, MailAuthenticationPattern? authenticationPattern, ConfusableCharacters characters)
    {
        this.KnowsSentMails = knowsSentMails;
        this.AuthenticationPattern = authenticationPattern;
        this.Characters = characters;

        this.sentToByAddress = Count(uses, static use => use.Address, static use => use.SentTo);
        this.sentToByDomain = Count(uses, static use => OrganizationOf(use.Address), static use => use.SentTo);
        this.receivedByAddress = Count(uses, static use => use.Address, static use => use.ReceivedFrom);
        this.receivedByDomain = Count(uses, static use => OrganizationOf(use.Address), static use => use.ReceivedFrom);

        this.ownDomains = FindOwnDomains(uses, username).ToFrozenSet(StringComparer.Ordinal);
        this.addressByName = this.FindNames(uses);
        this.KnownDomains = this.FindKnownDomains();
    }

    /// <summary>
    /// Whether the index holds the sent mails.
    /// </summary>
    public bool KnowsSentMails { get; }

    /// <summary>
    /// How the server signs its results about senders, or null when nobody knows.
    /// </summary>
    public MailAuthenticationPattern? AuthenticationPattern { get; }

    /// <summary>
    /// The characters which look alike.
    /// </summary>
    public ConfusableCharacters Characters { get; }

    /// <summary>
    /// The domains somebody may imitate, those the user has most to do with first.
    /// </summary>
    public IReadOnlyList<KnownMailDomain> KnownDomains { get; }

    /// <summary>
    /// The registered domain of an address, in the form in which domains are compared.
    /// </summary>
    /// <param name="address">The address.</param>
    public static string OrganizationOf(string address) => MailDomains.OrganizationOf(MailDomains.Normalize(MailDomains.OfAddress(address)));

    /// <summary>
    /// The registered domains at which the user has an address.
    /// </summary>
    /// <param name="uses">How often each address appears in the mails of the mailbox.</param>
    /// <param name="username">The name with which the user signs in, which often is their address.</param>
    /// <returns>Each domain once, see OrganizationOf.</returns>
    public static IReadOnlyList<string> FindOwnDomains(IEnumerable<MailAddressUse> uses, string username) => uses
        .Where(use => use.SentFrom > 0)
        .Select(use => use.Address)
        .Append(username)
        .Select(OrganizationOf)
        .Where(domain => domain.Length > 0)
        .Distinct(StringComparer.Ordinal)
        .ToList();

    /// <summary>
    /// How often the user wrote to an address.
    /// </summary>
    /// <param name="address">The address.</param>
    public long CountSentTo(string address) => this.sentToByAddress.GetValueOrDefault(address);

    /// <summary>
    /// How often the user wrote to somebody at a domain.
    /// </summary>
    /// <param name="organization">The registered domain, see OrganizationOf.</param>
    public long CountSentToDomain(string organization) => this.sentToByDomain.GetValueOrDefault(organization);

    /// <summary>
    /// How many mails came from an address.
    /// </summary>
    /// <param name="address">The address.</param>
    public long CountReceivedFrom(string address) => this.receivedByAddress.GetValueOrDefault(address);

    /// <summary>
    /// How many mails came from a domain.
    /// </summary>
    /// <param name="organization">The registered domain, see OrganizationOf.</param>
    public long CountReceivedFromDomain(string organization) => this.receivedByDomain.GetValueOrDefault(organization);

    /// <summary>
    /// Whether the user has an address at a domain.
    /// </summary>
    /// <param name="organization">The registered domain, see OrganizationOf.</param>
    public bool IsOwnDomain(string organization) => this.ownDomains.Contains(organization);

    /// <summary>
    /// The address which the user knows under a name.
    /// </summary>
    /// <param name="name">The name next to an address.</param>
    /// <returns>An address with this name, or null when the user knows nobody of this name, or people of several domains.</returns>
    public string? FindAddressOf(string name) => this.addressByName.GetValueOrDefault(this.Characters.Reduce(name.Trim()));

    private static FrozenDictionary<string, long> Count(IEnumerable<MailAddressUse> uses, Func<MailAddressUse, string> key, Func<MailAddressUse, long> count) => uses
        .Where(use => count(use) > 0)
        .GroupBy(key, StringComparer.OrdinalIgnoreCase)
        .Where(group => group.Key.Length > 0)
        .ToFrozenDictionary(group => group.Key, group => group.Sum(count), StringComparer.OrdinalIgnoreCase);

    /// <remarks>
    /// Names such as "Support" or "Newsletter" belong to many senders at once. Whatever name the user knows from several
    /// domains therefore says nothing. This also leaves out people who write from work and from home.
    /// </remarks>
    private FrozenDictionary<string, string> FindNames(IEnumerable<MailAddressUse> uses) => uses
        .Where(use => use.DisplayName.Length > 0 && !use.DisplayName.Contains('@'))
        .Where(use => use.SentTo > 0 || use.SentFrom > 0 || this.CountReceivedFrom(use.Address) >= MIN_MAILS_OF_A_KNOWN_DOMAIN)
        .GroupBy(use => this.Characters.Reduce(use.DisplayName.Trim()), StringComparer.Ordinal)
        .Where(group => group.Select(use => OrganizationOf(use.Address)).Distinct(StringComparer.Ordinal).Count() is 1)
        .ToFrozenDictionary(group => group.Key, group => group.First().Address, StringComparer.Ordinal);

    private IReadOnlyList<KnownMailDomain> FindKnownDomains()
    {
        var oftenReceived = this.receivedByDomain.Where(domain => domain.Value >= MIN_MAILS_OF_A_KNOWN_DOMAIN).Select(domain => domain.Key);
        return this.ownDomains.Concat(this.sentToByDomain.Keys).Concat(oftenReceived)
            .Distinct(StringComparer.Ordinal)
            .Select(domain => new KnownMailDomain(DomainAppearance.Of(domain, this.Characters), this.IsOwnDomain(domain), this.CountSentToDomain(domain) > 0, this.CountSentToDomain(domain) + this.CountReceivedFromDomain(domain)))
            .OrderByDescending(domain => domain.IsOwn)
            .ThenByDescending(domain => domain.WasWrittenTo)
            .ThenByDescending(domain => domain.Mails)
            .ToList();
    }
}