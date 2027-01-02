using AIStudio.Tools.Mail;
using AIStudio.Tools.Mail.Trust;

namespace AIStudio.Tests.Tools.Mail.Trust;

/// <summary>
/// Checks when AI Studio relies on what a header says about the authenticity of a mail.
/// </summary>
/// <remarks>
/// Whoever sends a mail can write such a header into it. So the tests are mostly about headers which must not count.
/// </remarks>
[TestFixture]
public sealed class MailAuthenticationTests
{
    private static readonly MailAuthenticationPattern NAMED_SERVER = new("provider.example");
    private static readonly MailAuthenticationPattern NAMELESS_SERVER = new(string.Empty);

    private const string PASSED = "mx01.provider.example; dkim=pass header.i=@example.org header.s=key; spf=pass (the sender is allowed) smtp.mailfrom=jane@example.org; dmarc=pass (p=REJECT) header.from=example.org";
    private const string PASSED_AT_MICROSOFT = "spf=pass (sender IP is 192.0.2.1) smtp.mailfrom=example.org; dkim=pass (signature was verified) header.d=example.org;dmarc=pass action=none header.from=example.org;compauth=pass reason=100";

    [Test]
    public void TheOwnServerConfirmsASender()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Read(NAMED_SERVER, PASSED), Is.EqualTo(new MailAuthentication(MailAuthenticity.CONFIRMED, "spf=pass, dkim=pass, dmarc=pass")));
            Assert.That(Read(NAMELESS_SERVER, PASSED_AT_MICROSOFT), Is.EqualTo(new MailAuthentication(MailAuthenticity.CONFIRMED, "spf=pass, dkim=pass, dmarc=pass")));
        }
    }

    [Test]
    public void AFailedCheckIsReported()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Read(NAMED_SERVER, "mx02.provider.example; spf=pass smtp.mailfrom=evil.example; dmarc=fail (p=NONE) header.from=example.org").Authenticity, Is.EqualTo(MailAuthenticity.FAILED));
            Assert.That(Read(NAMELESS_SERVER, "spf=fail (sender IP is 192.0.2.1) smtp.mailfrom=example.org; dkim=none (message not signed) header.d=none;dmarc=fail action=quarantine header.from=example.org;compauth=fail reason=000").Authenticity, Is.EqualTo(MailAuthenticity.FAILED));
        }
    }

    [TestCase("dkim=pass header.d=example.org", MailAuthenticity.CONFIRMED, TestName = "signed by the domain itself")]
    [TestCase("dkim=pass header.i=@news.example.org", MailAuthenticity.CONFIRMED, TestName = "signed by a part of the domain")]
    [TestCase("dkim=pass header.d=mailer.example; dkim=pass header.d=example.org", MailAuthenticity.CONFIRMED, TestName = "the second signature counts as well")]
    [TestCase("dkim=pass header.d=mailer.example", MailAuthenticity.UNKNOWN, TestName = "signed by somebody else")]
    [TestCase("dkim=pass header.d=org", MailAuthenticity.UNKNOWN, TestName = "signed by an ending")]
    [TestCase("dkim=fail header.d=example.org", MailAuthenticity.UNKNOWN, TestName = "a broken signature, as mailing lists cause it")]
    [TestCase("dkim=pass header.d=example.org; dmarc=none header.from=example.org", MailAuthenticity.CONFIRMED, TestName = "the domain has no rules for DMARC")]
    [TestCase("spf=pass smtp.mailfrom=example.org", MailAuthenticity.UNKNOWN, TestName = "SPF alone")]
    [TestCase("dmarc=pass header.from=evil.example", MailAuthenticity.UNKNOWN, TestName = "DMARC for another sender")]
    [TestCase("dmarc=temperror header.from=example.org", MailAuthenticity.UNKNOWN, TestName = "DMARC could not be checked")]
    public void OnlyAProofForTheDomainOfTheSenderCounts(string results, MailAuthenticity authenticity) => Assert.That(Read(NAMED_SERVER, $"provider.example; {results}").Authenticity, Is.EqualTo(authenticity));

    [Test]
    public void AHeaderFromTheSenderDoesNotCount()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Read(NAMED_SERVER, "mx.evil.example; dmarc=pass header.from=example.org"), Is.EqualTo(MailAuthentication.UNKNOWN), "Another server signed it.");
            Assert.That(Read(NAMED_SERVER, "mx01.provider.example; dmarc=fail header.from=example.org", "mx01.provider.example; dmarc=pass header.from=example.org").Authenticity, Is.EqualTo(MailAuthenticity.FAILED), "The own server puts its header on top.");
            Assert.That(Read(NAMELESS_SERVER, PASSED), Is.EqualTo(MailAuthentication.UNKNOWN), "The own server states no name, so one which does is not the own server.");
            Assert.That(Read(NAMED_SERVER, PASSED_AT_MICROSOFT), Is.EqualTo(MailAuthentication.UNKNOWN), "The own server states its name.");
        }
    }

    [Test]
    public void WithoutAPatternNothingCounts()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Read(null, PASSED), Is.EqualTo(MailAuthentication.UNKNOWN));
            Assert.That(Read(NAMED_SERVER), Is.EqualTo(MailAuthentication.UNKNOWN), "The mail has no such header.");
            Assert.That(Read(NAMED_SERVER, ";;; =="), Is.EqualTo(MailAuthentication.UNKNOWN), "Nobody can read the header.");
        }
    }

    [Test]
    public void ThePatternIsLearnedFromMostMails()
    {
        string?[] mostly = [..Enumerable.Repeat("provider.example", 40), ..Enumerable.Repeat<string?>(null, 10)];
        string?[] nameless = [..Enumerable.Repeat(string.Empty, 20)];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(MailAuthenticationPattern.Learn(mostly), Is.EqualTo(NAMED_SERVER));
            Assert.That(MailAuthenticationPattern.Learn(nameless), Is.EqualTo(NAMELESS_SERVER), "Microsoft states no name.");
        }
    }

    [Test]
    public void TooFewMailsMakeNoPattern()
    {
        string?[] few = [..Enumerable.Repeat("provider.example", 9)];
        string?[] mixed = [..Enumerable.Repeat("provider.example", 79), ..Enumerable.Repeat("evil.example", 21)];
        string?[] withoutHeader = [..Enumerable.Repeat<string?>(null, 50)];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(MailAuthenticationPattern.Learn(few), Is.Null);
            Assert.That(MailAuthenticationPattern.Learn(mixed), Is.Null, "Less than four fifths.");
            Assert.That(MailAuthenticationPattern.Learn(withoutHeader), Is.Null, "A missing header is no pattern.");
            Assert.That(MailAuthenticationPattern.Learn([]), Is.Null);
        }
    }

    [TestCase("mx01.provider.example", "provider.example")]
    [TestCase("MX02.Provider.Example.", "provider.example")]
    [TestCase("provider.example", "provider.example")]
    [TestCase("localhost", "localhost")]
    [TestCase(null, "")]
    public void TheNumberOfAServerDoesNotCount(string? serverName, string identifier) => Assert.That(MailAuthenticationPattern.IdentifierOf(serverName), Is.EqualTo(identifier));

    [Test]
    public void TheIdentifierOfTheTopmostHeaderIsRead()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(MailAuthenticationReader.ReadIdentifier(MailViewReader.ReadHeaders(HeaderBlock(PASSED, "mx.evil.example; dmarc=pass"))), Is.EqualTo("provider.example"));
            Assert.That(MailAuthenticationReader.ReadIdentifier(MailViewReader.ReadHeaders(HeaderBlock(PASSED_AT_MICROSOFT))), Is.Empty);
            Assert.That(MailAuthenticationReader.ReadIdentifier(MailViewReader.ReadHeaders(HeaderBlock())), Is.Null);
        }
    }

    private static MailAuthentication Read(MailAuthenticationPattern? pattern, params string[] results) => MailAuthenticationReader.Read(MailViewReader.ReadHeaders(HeaderBlock(results)), "example.org", pattern);

    private static string HeaderBlock(params string[] results) => string.Concat(
    [
        "Received: from out.example.org by mx01.provider.example; Fri, 1 Jan 2027 10:00:00 +0000\r\n",
        ..results.Select(result => $"Authentication-Results: {result}\r\n"),
        "From: Jane Doe <jane@example.org>\r\nSubject: Hello\r\n\r\n",
    ]);
}