using AIStudio.Tools.Mail.Trust;

namespace AIStudio.Tests.Tools.Mail.Trust;

/// <summary>
/// Checks which domains count as an imitation of another one.
/// </summary>
/// <remarks>
/// An imitation makes a mail suspicious whatever the model thinks of it. So nothing harmless may count as one.
/// </remarks>
[TestFixture]
public sealed class DomainAppearanceTests
{
    private ConfusableCharacters characters = null!;

    [OneTimeSetUp]
    public async Task LoadTable() => this.characters = await ConfusableCharacters.LoadAsync();

    [TestCase("rnicrosoft.example", "microsoft.example", TestName = "rn reads like m")]
    [TestCase("paypa1.example", "paypal.example", TestName = "1 reads like l")]
    [TestCase("g00gle.example", "google.example", TestName = "0 reads like o")]
    [TestCase("PaypaI.example", "paypal.example", TestName = "a capital I reads like l")]
    [TestCase("vvikipedia.example", "wikipedia.example", TestName = "vv reads like w")]
    [TestCase("clienst.example", "dienst.example", TestName = "cl reads like d")]
    [TestCase("\u0440\u0430\u0443\u0440\u0430\u04CF.example", "paypal.example", TestName = "a name all in Cyrillic letters")]
    [TestCase("ex\u0430mple-bank.test", "example-bank.test", TestName = "one Cyrillic letter")]
    [TestCase("login.paypa1.example", "www.paypal.example", TestName = "the names of servers do not count")]
    [TestCase("xn--exmple-bank-zij.test", "example-bank.test", TestName = "the form for the Internet")]
    public void AnImitationIsFound(string domain, string known) => Assert.That(this.Of(domain).LooksLike(this.Of(known)), Is.True);

    [TestCase("dlr.example", "dhl.example")]
    [TestCase("m\u00FCller.example", "muller.example")]
    [TestCase("mueller.example", "m\u00FCller.example")]
    [TestCase("example.org", "example.com")]
    [TestCase("example.org", "EXAMPLE.org")]
    [TestCase("mail.example.org", "www.example.org")]
    [TestCase("info.example", "lnfo.example")]
    [TestCase("", "example.org")]
    public void AnythingElseIsNoImitation(string domain, string known) => Assert.That(this.Of(domain).LooksLike(this.Of(known)), Is.False);

    [Test]
    public void AMixtureWhichReadsLikeLatinImitatesLatin()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Of("ex\u0430mple.test").ImitatesLatin, Is.True, "A Cyrillic letter among Latin ones.");
            Assert.That(this.Of("gr\u03BFup.test").ImitatesLatin, Is.True, "A Greek letter among Latin ones.");
        }
    }

    [TestCase("example.org", TestName = "plain Latin")]
    [TestCase("m\u00FCller.example", TestName = "a German umlaut")]
    [TestCase("bal\u0131kesir.example", TestName = "a Turkish letter without a dot")]
    [TestCase("\u6771\u4EAC\u30BF\u30EF\u30FC.example", TestName = "Japanese in two scripts")]
    [TestCase("\u6771\u4EACshop.example", TestName = "Japanese with Latin letters")]
    [TestCase("\u043C\u043E\u0441\u043A\u0432\u0430.example", TestName = "Cyrillic only")]
    [TestCase("\u043C\u043E\u0441\u043A\u0432\u0430-shop.example", TestName = "Cyrillic with Latin letters which nobody takes for Latin")]
    [TestCase("\uD55C\uAD6D.example", TestName = "Korean")]
    public void ALegitimateNameDoesNotImitateLatin(string domain) => Assert.That(this.Of(domain).ImitatesLatin, Is.False);

    [Test]
    public void ANameAllInAnotherScriptIsNotPlainLatin()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Of("\u0440\u0430\u0443\u0440\u0430\u04CF.example").HasForeignLetters, Is.True);
            Assert.That(this.Of("\u0440\u0430\u0443\u0440\u0430\u04CF.example").ImitatesLatin, Is.False, "Alone, such a name is only a hint: without a known domain it looks like, it may be a word of its language.");
            Assert.That(this.Of("example.org").HasForeignLetters, Is.False);
        }
    }

    [TestCase("exampl.test", "example.test", true, TestName = "a letter less")]
    [TestCase("examplee.test", "example.test", true, TestName = "a letter more")]
    [TestCase("exanple.test", "example.test", true, TestName = "another letter")]
    [TestCase("exmaple.test", "example.test", true, TestName = "two letters swapped")]
    [TestCase("example.test", "example.test", false, TestName = "the same")]
    [TestCase("exmapel.test", "example.test", false, TestName = "two differences")]
    [TestCase("dlr.test", "dhr.test", false, TestName = "too short")]
    public void OneDifferenceMakesANameSimilar(string domain, string known, bool isSimilar)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Of(domain).IsSimilarTo(this.Of(known)), Is.EqualTo(isSimilar));
            Assert.That(this.Of(known).IsSimilarTo(this.Of(domain)), Is.EqualTo(isSimilar));
        }
    }

    private DomainAppearance Of(string domain) => DomainAppearance.Of(domain, this.characters);
}