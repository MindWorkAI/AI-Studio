using AIStudio.Tools.Mail.Trust;

namespace AIStudio.Tests.Tools.Mail.Trust;

/// <summary>
/// Checks how the domain of an address is read, and which domains belong to the same owner.
/// </summary>
[TestFixture]
public sealed class MailDomainsTests
{
    [TestCase("jane@example.org", "example.org")]
    [TestCase("jane@Example.ORG.", "Example.ORG")]
    [TestCase("\"jane@home\"@example.org", "example.org")]
    [TestCase("root", "")]
    [TestCase("", "")]
    public void TheDomainOfAnAddressIsReadAsWritten(string address, string domain) => Assert.That(MailDomains.OfAddress(address), Is.EqualTo(domain));

    [TestCase("XN--Mller-KVA.Example", "m\u00FCller.example")]
    [TestCase("M\u00DCLLER.example", "m\u00FCller.example")]
    [TestCase("example.org.", "example.org")]
    [TestCase("xn--\u00FC.example", "xn--\u00FC.example", Description = "What cannot be decoded stays as it is.")]
    public void ADomainIsComparedInUnicodeAndLowerCase(string domain, string normalized) => Assert.That(MailDomains.Normalize(domain), Is.EqualTo(normalized));

    [TestCase("bank.example", "bank.example")]
    [TestCase("m\u00FCller.example", "m\u00FCller.example (xn--mller-kva.example)")]
    [TestCase("b\u0430nk.example", "b\u0430nk.example (xn--bnk-6cd.example)", Description = "The letter in the middle is a Cyrillic one.")]
    [TestCase("\u00FC..example", "\u00FC..example", Description = "What cannot be encoded stays as it is.")]
    public void ADomainIsShownSoThatNobodyTakesItForAnother(string domain, string description) => Assert.That(MailDomains.Describe(domain), Is.EqualTo(description));

    [TestCase("example.org", "example.org")]
    [TestCase("mail.news.example.org", "example.org")]
    [TestCase("mail.example.co.uk", "example.co.uk")]
    [TestCase("example.co.uk", "example.co.uk")]
    [TestCase("mail.dlr.de", "dlr.de")]
    [TestCase("mail.co.example", "co.example")]
    [TestCase("localhost", "localhost")]
    [TestCase("192.0.2.10", "192.0.2.10")]
    [TestCase("[2001:db8::1]", "[2001:db8::1]")]
    [TestCase("", "")]
    public void TheRegisteredPartOfADomainIsFound(string domain, string organization) => Assert.That(MailDomains.OrganizationOf(domain), Is.EqualTo(organization));

    [TestCase("mail.example.org", "Example.org", true)]
    [TestCase("news.example.org", "shop.example.org", true)]
    [TestCase("m\u00FCller.example", "www.xn--mller-kva.example", true)]
    [TestCase("example.org", "example.com", false)]
    [TestCase("example.org.evil.example", "example.org", false)]
    [TestCase("one.co.uk", "two.co.uk", false)]
    public void DomainsOfOneOwnerBelongTogether(string domain, string otherDomain, bool belongTogether) => Assert.That(MailDomains.BelongTogether(domain, otherDomain), Is.EqualTo(belongTogether));
}