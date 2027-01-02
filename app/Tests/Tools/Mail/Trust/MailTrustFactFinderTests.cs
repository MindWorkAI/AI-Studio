using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Mail.Trust;

using MimeKit;

namespace AIStudio.Tests.Tools.Mail.Trust;

/// <summary>
/// Checks what AI Studio finds out about a mail by itself.
/// </summary>
/// <remarks>
/// The user of these tests is john@home.example. They write to jane@partner.example and to the shop, and read a newsletter.
/// </remarks>
[TestFixture]
public sealed class MailTrustFactFinderTests
{
    private const string PARTNER = "Jane Doe <jane@partner.example>";

    private static readonly MailAddressUse[] USES =
    [
        new("john@home.example", "John Doe", 0, 0, 40),
        new("jane@partner.example", "Jane Doe", 12, 9, 0),
        new("orders@paypal.example", "PayPal", 1, 3, 0),
        new("news@newsletter-service.example", "The Newsletter", 0, 50, 0),
        new("support@one.example", "Support", 3, 3, 0),
        new("support@two.example", "Support", 3, 3, 0),
        new("once@stranger.example", "Somebody", 0, 1, 0),
    ];

    private ConfusableCharacters characters = null!;

    [OneTimeSetUp]
    public async Task LoadTable() => this.characters = await ConfusableCharacters.LoadAsync();

    [Test]
    public void AMailFromAContactShowsNothing()
    {
        var facts = this.Find(PARTNER, body: "Hello John, see [our page](https://www.partner.example/offer).");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(facts.Signals, Is.Empty);
            Assert.That(facts.WroteToSender, Is.True);
            Assert.That(facts.OtherMailsFromSender, Is.EqualTo(8), "The checked mail is one of the nine.");
            Assert.That(facts.Authenticity, Is.EqualTo(MailAuthenticity.CONFIRMED));
            Assert.That(MailTrustLimits.BestLevelFor(facts), Is.EqualTo(MailTrustLevel.NO_WARNING_SIGNS));
        }
    }

    [Test]
    public void AnImitatedDomainIsFoundWhereverTheUserKnowsTheRealOne()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Find("PayPal <orders@paypa1.example>").Signals, Does.Contain(new MailTrustSignal(MailTrustSignalKind.DOMAIN_LOOKS_LIKE_KNOWN_ONE, "paypa1.example", "paypal.example")), "The user wrote there only once.");
            Assert.That(this.Find("Boss <boss@h0me.example>").Signals, Does.Contain(new MailTrustSignal(MailTrustSignalKind.DOMAIN_LOOKS_LIKE_KNOWN_ONE, "h0me.example", "home.example")), "The own domain.");
            Assert.That(this.Find("News <news@newsIetter-service.example>").Signals, Does.Contain(new MailTrustSignal(MailTrustSignalKind.DOMAIN_LOOKS_LIKE_KNOWN_ONE, "newsietter-service.example", "newsletter-service.example")), "The user only heard from there.");
        }
    }

    [Test]
    public void TheRealDomainIsNoImitationOfTheFalseOne()
    {
        // The user answered the fraudster once, in another mail:
        MailAddressUse[] uses = [..USES, new("orders@paypa1.example", "PayPal", 1, 2, 0), new("news@newsIetter-service.example", "News", 0, 6, 0)];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Find("PayPal <orders@paypal.example>", uses: uses).Warnings, Is.Empty);
            Assert.That(this.Find("The Newsletter <news@newsletter-service.example>", uses: uses).Warnings, Is.Empty, "It sent far more mails than the other one.");
        }
    }

    [Test]
    public void AnAnswerToTheCheckedMailDoesNotMakeTheSenderAContact()
    {
        MailAddressUse[] uses = [..USES, new("orders@paypa1.example", "PayPal", 1, 1, 0)];
        var facts = this.Find("PayPal <orders@paypa1.example>", uses: uses, answerRecipients: ["orders@paypa1.example"]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(facts.WroteToSender, Is.False);
            Assert.That(facts.Signals.Select(signal => signal.Kind), Does.Contain(MailTrustSignalKind.DOMAIN_LOOKS_LIKE_KNOWN_ONE));
        }
    }

    [Test]
    public void AMixtureOfScriptsNeedsNoKnownDomain() => Assert.That(this.Find("Bank <info@ex\u0430mple-bank.example>").Signals, Does.Contain(new MailTrustSignal(MailTrustSignalKind.DOMAIN_MIXES_SCRIPTS, "ex\u0430mple-bank.example")));

    [Test]
    public void AKnownNameWithAnotherAddressIsAWarning()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Find("Jane Doe <jane.doe@freemail.example>").Warnings, Is.EqualTo(new[] { new MailTrustSignal(MailTrustSignalKind.KNOWN_NAME_WITH_OTHER_ADDRESS, "jane.doe@freemail.example", "jane@partner.example") }));
            Assert.That(this.Find("Jane Doe <jd@mail.partner.example>").Warnings, Is.Empty, "The same organization.");
            Assert.That(this.Find("Support <support@three.example>").Warnings, Is.Empty, "The user knows this name from several domains, so it says nothing.");
            Assert.That(this.Find("Somebody <other@freemail.example>").Warnings, Is.Empty, "The user heard from somebody of this name only once.");
        }
    }

    [Test]
    public void AnAddressInTheNameIsAWarning()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Find("\"jane@partner.example\" <x@evil.example>").Warnings, Is.EqualTo(new[] { new MailTrustSignal(MailTrustSignalKind.NAME_CONTAINS_OTHER_ADDRESS, "jane@partner.example", "x@evil.example") }));
            Assert.That(this.Find("\"jane@partner.example via List\" <list@lists.example>", headers: "List-Id: <list.lists.example>\r\n").Warnings, Is.Empty, "Mailing lists write the real sender there.");
            Assert.That(this.Find("\"jane@partner.example\" <jane@partner.example>").Warnings, Is.Empty, "Their own address.");
        }
    }

    [Test]
    public void AnAnswerToAnotherDomainIsAWarning()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Find(PARTNER, replyTo: "jane@freemail.example").Warnings, Is.EqualTo(new[] { new MailTrustSignal(MailTrustSignalKind.REPLY_GOES_TO_OTHER_DOMAIN, "jane@freemail.example", "jane@partner.example") }));
            Assert.That(this.Find(PARTNER, replyTo: "office@news.partner.example").Warnings, Is.Empty, "The same organization.");
            Assert.That(this.Find(PARTNER, replyTo: "list@lists.example", headers: "List-Id: <list.lists.example>\r\n").Warnings, Is.Empty, "A mailing list.");
            Assert.That(this.Find("Shop <shop@stranger.example>", replyTo: "jane@partner.example").Warnings, Is.Empty, "The user writes there anyway.");
            Assert.That(this.Find(PARTNER, replyTo: "jane@p\u0430rtner.example").Signals.Select(signal => signal.Kind), Does.Contain(MailTrustSignalKind.DOMAIN_LOOKS_LIKE_KNOWN_ONE), "The address for answers may imitate somebody as well.");
        }
    }

    [Test]
    public void SeveralSendersAreAWarningAndStayUnconfirmed()
    {
        var facts = this.Find($"{PARTNER}, x@evil.example");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(facts.Warnings, Is.EqualTo(new[] { new MailTrustSignal(MailTrustSignalKind.SEVERAL_SENDERS, "2") }));
            Assert.That(facts.Authenticity, Is.EqualTo(MailAuthenticity.UNKNOWN));
            Assert.That(facts.WroteToSender, Is.False);
        }
    }

    [Test]
    public void LinksWhichDeceiveAreWarnings()
    {
        var facts = this.Find(PARTNER, body: "[www.partner.example](https://evil.example/a), [Pay](http://1.1.1.1/b), [Sign in](https://login.paypa1.example/c), [Printer](http://192.168.0.7/)");

        Assert.That(facts.Warnings, Is.EquivalentTo(new[]
        {
            new MailTrustSignal(MailTrustSignalKind.LINK_NAMES_OTHER_SERVER, "evil.example", "www.partner.example"),
            new MailTrustSignal(MailTrustSignalKind.LINK_TO_IP_ADDRESS, "1.1.1.1"),
            new MailTrustSignal(MailTrustSignalKind.LINK_TO_IMITATED_DOMAIN, "paypa1.example", "paypal.example"),
        }), "A device in the own network has no name, either, so its address is no warning.");
    }

    [Test]
    public void ManyLinksOfOneKindCountOnlyAFewTimes()
    {
        var body = string.Join(' ', Enumerable.Range(1, 20).Select(number => $"[Pay](http://1.1.1.{number}/)"));

        Assert.That(this.Find(PARTNER, body: body).Signals, Has.Count.EqualTo(3));
    }

    [Test]
    public void AnAttachmentWhichRunsCodeIsAWarning()
    {
        var facts = this.Find(PARTNER, attachments: ["Invoice.pdf.exe", "Offer.pdf", "Table.XLSM"]);

        Assert.That(facts.Warnings, Is.EqualTo(new[] { new MailTrustSignal(MailTrustSignalKind.RISKY_ATTACHMENT, "Invoice.pdf.exe"), new MailTrustSignal(MailTrustSignalKind.RISKY_ATTACHMENT, "Table.XLSM") }));
    }

    [Test]
    public void HarmlessPeculiaritiesAreOnlyHints()
    {
        var facts = this.Find("Shop <info@m\u00FCller.example>", headers: "Return-Path: <bounce@mailer.example>\r\n");
        var similar = this.Find("Partner <info@partners.example>");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(facts.Signals, Is.EqualTo(new[] { new MailTrustSignal(MailTrustSignalKind.DOMAIN_HAS_FOREIGN_LETTERS, "m\u00FCller.example"), new MailTrustSignal(MailTrustSignalKind.OTHER_RETURN_PATH, "mailer.example") }));
            Assert.That(facts.Warnings, Is.Empty);
            Assert.That(similar.Signals, Is.EqualTo(new[] { new MailTrustSignal(MailTrustSignalKind.DOMAIN_IS_SIMILAR_TO_KNOWN_ONE, "partners.example", "partner.example") }));
        }
    }

    [Test]
    public void WithoutTheSentMailsNobodyKnowsWhomTheUserWroteTo() => Assert.That(this.Find(PARTNER, knowsSentMails: false).WroteToSender, Is.Null);

    [Test]
    public void AnEncryptedMailSaysSo() => Assert.That(this.Find(PARTNER, encryptionKind: MailEncryptionKind.PGP_MIME).IsEncrypted, Is.True);

    private MailTrustFacts Find(string from, string body = "Hello John", string replyTo = "", string headers = "", MailAddressUse[]? uses = null, bool knowsSentMails = true, string[]? answerRecipients = null, string[]? attachments = null, MailEncryptionKind encryptionKind = MailEncryptionKind.NONE)
    {
        var headerBlock = $"Authentication-Results: mx01.provider.example; dmarc=pass\r\n{headers}From: {from}\r\n{(replyTo.Length > 0 ? $"Reply-To: {replyTo}\r\n" : string.Empty)}Subject: Hello\r\n\r\n";
        List<MailPartRecord> parts =
        [
            new(MailPartKind.HEADERS, string.Empty, "text/rfc822-headers", 0, headerBlock, MailPartTextState.EXTRACTED),
            new(MailPartKind.BODY, string.Empty, "text/html", 0, body, MailPartTextState.EXTRACTED),
            ..(attachments ?? []).Select(name => new MailPartRecord(MailPartKind.ATTACHMENT, name, "application/octet-stream", 0, null, MailPartTextState.UNSUPPORTED_TYPE)),
        ];

        HeaderList headerList = MailViewReader.ReadHeaders(headerBlock);
        var mail = new MailRecord("mail", "mail@example.org", string.Empty, [], null, DateTimeOffset.UnixEpoch, MailImportance.NORMAL, encryptionKind, "hash", DateTimeOffset.UnixEpoch, MailSummaryReader.ReadAddresses(headerList), parts, []);
        var knowledge = new MailboxKnowledge(uses ?? USES, knowsSentMails, "john@home.example", new("provider.example"), this.characters);
        return MailTrustFactFinder.Find(mail, headerList, knowledge, answerRecipients ?? []);
    }
}