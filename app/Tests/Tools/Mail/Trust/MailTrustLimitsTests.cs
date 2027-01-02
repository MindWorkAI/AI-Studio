using AIStudio.Tools.Mail.Trust;

namespace AIStudio.Tests.Tools.Mail.Trust;

/// <summary>
/// Checks how far a model may judge a mail better than the facts and the signs it found do: not at all.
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

    private static IEnumerable<TestCaseData> SignLimits()
    {
        yield return SignCase("a stranger demands something and is in a hurry", MailTrustLevel.SUSPICIOUS, MailAuthenticity.CONFIRMED, false, MailContentSign.ASKS_FOR_SENSITIVE_DATA, MailContentSign.URGES_OR_THREATENS);
        yield return SignCase("nobody knows the sent mails, so the sender counts as a stranger", MailTrustLevel.SUSPICIOUS, MailAuthenticity.UNKNOWN, null, MailContentSign.ASKS_FOR_LOGIN, MailContentSign.TEMPTING_OFFER);
        yield return SignCase("somebody the user writes to is in a hurry", MailTrustLevel.NO_WARNING_SIGNS, MailAuthenticity.CONFIRMED, true, MailContentSign.ASKS_FOR_PAYMENT, MailContentSign.URGES_OR_THREATENS);
        yield return SignCase("an internal mail is in a hurry", MailTrustLevel.NO_WARNING_SIGNS, MailAuthenticity.UNKNOWN, true, MailContentSign.ASKS_TO_OPEN_ATTACHMENT, MailContentSign.URGES_OR_THREATENS);
        yield return SignCase("somebody may have forged the address of a person the user writes to", MailTrustLevel.SUSPICIOUS, MailAuthenticity.FAILED, true, MailContentSign.ASKS_FOR_PAYMENT, MailContentSign.ASKS_FOR_SECRECY);
        yield return SignCase("several demands without any pressure, as of a bank", MailTrustLevel.NO_WARNING_SIGNS, MailAuthenticity.CONFIRMED, false, MailContentSign.ASKS_FOR_LOGIN, MailContentSign.ASKS_TO_OPEN_ATTACHMENT);
        yield return SignCase("mere advertising", MailTrustLevel.NO_WARNING_SIGNS, MailAuthenticity.CONFIRMED, false, MailContentSign.TEMPTING_OFFER, MailContentSign.URGES_OR_THREATENS);
        yield return SignCase("a false name, whoever it is", MailTrustLevel.SUSPICIOUS, MailAuthenticity.CONFIRMED, true, MailContentSign.PRETENDS_TO_BE_SOMEBODY_ELSE);
        yield return SignCase("no sign at all", MailTrustLevel.NO_WARNING_SIGNS, MailAuthenticity.CONFIRMED, false);
    }

    [TestCaseSource(nameof(SignLimits))]
    public void NoModelGetsBelowTheSignsItFound(MailTrustLevel bestLevel, MailTrustFacts facts, MailContentSign[] signs) => Assert.That(MailTrustLimits.BestLevelFor(signs, facts), Is.EqualTo(bestLevel));

    /// <summary>
    /// A new sign without a group of its own would count as a pressure.
    /// </summary>
    [Test]
    public void EachSignHasItsGroup() => Assert.That(
        Enum.GetValues<MailContentSign>().GroupBy(sign => sign.Group).ToDictionary(group => group.Key, group => group.Count()),
        Is.EquivalentTo(new Dictionary<MailContentSignGroup, int> { [MailContentSignGroup.DEMAND] = 4, [MailContentSignGroup.PRESSURE] = 4, [MailContentSignGroup.DECEPTION] = 1 }));

    [Test]
    public void OnlyTheImitationOfADomainIsDefinite() => Assert.That(
        Enum.GetValues<MailTrustSignalKind>().Where(kind => kind.Weight is MailTrustSignalWeight.IMITATION),
        Is.EquivalentTo(new[] { MailTrustSignalKind.DOMAIN_LOOKS_LIKE_KNOWN_ONE, MailTrustSignalKind.DOMAIN_MIXES_SCRIPTS }),
        "Anything else has harmless reasons as well, so the model decides about it.");

    private static TestCaseData Case(string name, MailTrustLevel bestLevel, MailAuthenticity authenticity, bool? wroteToSender, params MailTrustSignal[] signals) =>
        new TestCaseData(bestLevel, new MailTrustFacts(authenticity, string.Empty, wroteToSender, 0, false, signals)).SetArgDisplayNames(name);

    private static TestCaseData SignCase(string name, MailTrustLevel bestLevel, MailAuthenticity authenticity, bool? wroteToSender, params MailContentSign[] signs) =>
        new TestCaseData(bestLevel, new MailTrustFacts(authenticity, string.Empty, wroteToSender, 0, false, []), signs).SetArgDisplayNames(name);
}