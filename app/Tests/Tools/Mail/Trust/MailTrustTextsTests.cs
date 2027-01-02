using AIStudio.Tools.Mail.Trust;

using MudBlazor;

namespace AIStudio.Tests.Tools.Mail.Trust;

/// <summary>
/// Checks that the user finds words for everything a check of a mail can find out, in US English.
/// </summary>
[TestFixture]
public sealed class MailTrustTextsTests
{
    private const string SUBJECT = "first.example";
    private const string REFERENCE = "second.example";

    [Test]
    public void EachLevelHasItsOwnWordsAndSymbol()
    {
        var levels = Enum.GetValues<MailTrustLevel>();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(levels.Select(level => level.Label), Is.Unique);
            Assert.That(levels.Select(level => level.Explanation), Is.Unique);
            Assert.That(levels.Select(level => level.Icon), Is.Unique, "Not everybody can tell the colors apart.");
        }
    }

    /// <summary>
    /// People read green as an all-clear, which a stranger must not get.
    /// </summary>
    [Test]
    public void OnlyTheBestLevelIsGreen() => Assert.That(Enum.GetValues<MailTrustLevel>().Where(level => level.Color is Color.Success), Is.EqualTo(new[] { MailTrustLevel.NO_WARNING_SIGNS }));

    [Test]
    public void EachWarningNamesWhatItIsAboutAndAHintStaysSilent([Values] MailTrustSignalKind kind)
    {
        var explanation = new MailTrustSignal(kind, SUBJECT, REFERENCE).Explanation;
        if (kind.Weight is MailTrustSignalWeight.HINT)
            Assert.That(explanation, Is.Empty);
        else
            Assert.That(explanation, Does.Contain(SUBJECT));
    }

    /// <summary>
    /// Mixing up both names would turn the warning around.
    /// </summary>
    [TestCase(MailTrustSignalKind.DOMAIN_LOOKS_LIKE_KNOWN_ONE, "The domain 'first.example' looks like 'second.example', which you know, but it is another one.")]
    [TestCase(MailTrustSignalKind.KNOWN_NAME_WITH_OTHER_ADDRESS, "You know the name of the sender with the address 'second.example', but this mail comes from 'first.example'.")]
    [TestCase(MailTrustSignalKind.NAME_CONTAINS_OTHER_ADDRESS, "The name of the sender contains the address 'first.example', but the mail comes from 'second.example'.")]
    [TestCase(MailTrustSignalKind.REPLY_GOES_TO_OTHER_DOMAIN, "An answer would go to 'first.example' instead of the sender 'second.example'.")]
    [TestCase(MailTrustSignalKind.LINK_NAMES_OTHER_SERVER, "The text of a link names 'second.example', but the link leads to 'first.example'.")]
    [TestCase(MailTrustSignalKind.LINK_TO_IMITATED_DOMAIN, "A link leads to 'first.example', which looks like 'second.example', a domain you know, but it is another one.")]
    public void BothNamesStandInTheirPlaces(MailTrustSignalKind kind, string explanation) => Assert.That(new MailTrustSignal(kind, SUBJECT, REFERENCE).Explanation, Is.EqualTo(explanation));

    [Test]
    public void ALinkToMixedLettersNamesNoKnownDomain() => Assert.That(new MailTrustSignal(MailTrustSignalKind.LINK_TO_IMITATED_DOMAIN, SUBJECT).Explanation, Does.Contain(SUBJECT).And.Not.Contain("''"));

    [Test]
    public void EachReasonForAMissingRatingAndEachResultOfTheServerHasItsOwnWords()
    {
        var issues = Enum.GetValues<MailTrustIssue>();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(issues.Select(issue => issue.Explanation), Is.Unique);
            Assert.That(issues.Where(issue => issue.Explanation.Length is 0), Is.EqualTo(new[] { MailTrustIssue.NONE }));
            Assert.That(Enum.GetValues<MailAuthenticity>().Select(authenticity => authenticity.Explanation), Is.Unique);
        }
    }
}