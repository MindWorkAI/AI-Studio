using AIStudio.Tools.Mail.Trust;

namespace AIStudio.Tests.Tools.Mail.Trust;

/// <summary>
/// Checks how far a model may judge a mail better than the facts do: not at all.
/// </summary>
[TestFixture]
public sealed class MailTrustLimitsTests
{
    private static readonly MailTrustSignal IMITATION = new(MailTrustSignalKind.DOMAIN_LOOKS_LIKE_KNOWN_ONE, "paypa1.example", "paypal.example");
    private static readonly MailTrustSignal WARNING = new(MailTrustSignalKind.LINK_TO_IP_ADDRESS, "192.0.2.1");
    private static readonly MailTrustSignal HINT = new(MailTrustSignalKind.OTHER_RETURN_PATH, "mailer.example");

    private static IEnumerable<TestCaseData> Limits()
    {
        yield return Case("the server confirmed somebody the user writes to", MailTrustLevel.NO_WARNING_SIGNS, MailAuthenticity.CONFIRMED, true);
        yield return Case("a mere hint changes nothing", MailTrustLevel.NO_WARNING_SIGNS, MailAuthenticity.CONFIRMED, true, HINT);
        yield return Case("a warning about somebody the user writes to", MailTrustLevel.HARDLY_ANY_WARNING_SIGNS, MailAuthenticity.CONFIRMED, true, WARNING);
        yield return Case("the server confirmed a stranger", MailTrustLevel.HARDLY_ANY_WARNING_SIGNS, MailAuthenticity.CONFIRMED, false);
        yield return Case("the server confirmed somebody, and nobody knows the sent mails", MailTrustLevel.HARDLY_ANY_WARNING_SIGNS, MailAuthenticity.CONFIRMED, null);
        yield return Case("an internal mail without any result", MailTrustLevel.HARDLY_ANY_WARNING_SIGNS, MailAuthenticity.UNKNOWN, true);
        yield return Case("a stranger without any result", MailTrustLevel.UNCLEAR, MailAuthenticity.UNKNOWN, false);
        yield return Case("no result, and nobody knows the sent mails", MailTrustLevel.UNCLEAR, MailAuthenticity.UNKNOWN, null);
        yield return Case("the check failed, as for mailing lists", MailTrustLevel.UNCLEAR, MailAuthenticity.FAILED, true);
        yield return Case("the check failed, and a mere hint", MailTrustLevel.UNCLEAR, MailAuthenticity.FAILED, false, HINT);
        yield return Case("the check failed, and a warning", MailTrustLevel.SUSPICIOUS, MailAuthenticity.FAILED, true, WARNING);
        yield return Case("an imitated domain", MailTrustLevel.SUSPICIOUS, MailAuthenticity.CONFIRMED, true, IMITATION);
    }

    [TestCaseSource(nameof(Limits))]
    public void NoModelGetsBelowTheFacts(MailTrustLevel bestLevel, MailTrustFacts facts)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(MailTrustLimits.BestLevelFor(facts), Is.EqualTo(bestLevel));
            Assert.That(MailTrustLimits.Apply(MailTrustLevel.NO_WARNING_SIGNS, facts), Is.EqualTo(bestLevel), "A mail which talks the model round gains nothing.");
            Assert.That(MailTrustLimits.Apply(MailTrustLevel.PROBABLY_FRAUD, facts), Is.EqualTo(MailTrustLevel.PROBABLY_FRAUD), "The model may always be stricter.");
        }
    }

    [Test]
    public void AnEncryptedMailNeverGetsTheBestLevel()
    {
        var facts = new MailTrustFacts(MailAuthenticity.CONFIRMED, string.Empty, true, 10, true, []);

        Assert.That(MailTrustLimits.BestLevelFor(facts), Is.EqualTo(MailTrustLevel.HARDLY_ANY_WARNING_SIGNS));
    }

    [Test]
    public void OnlyTheImitationOfADomainIsDefinite() => Assert.That(
        Enum.GetValues<MailTrustSignalKind>().Where(kind => kind.Weight is MailTrustSignalWeight.IMITATION),
        Is.EquivalentTo(new[] { MailTrustSignalKind.DOMAIN_LOOKS_LIKE_KNOWN_ONE, MailTrustSignalKind.DOMAIN_MIXES_SCRIPTS }),
        "Anything else has harmless reasons as well, so the model decides about it.");

    private static TestCaseData Case(string name, MailTrustLevel bestLevel, MailAuthenticity authenticity, bool? wroteToSender, params MailTrustSignal[] signals) =>
        new TestCaseData(bestLevel, new MailTrustFacts(authenticity, string.Empty, wroteToSender, 0, false, signals)).SetArgDisplayNames(name);
}