using AIStudio.Tools.Mail;
using AIStudio.Tools.Mail.Trust;

namespace AIStudio.Tests.Tools.Mail.Trust;

/// <summary>
/// Checks which links AI Studio finds in a mail, and what their texts claim.
/// </summary>
[TestFixture]
public sealed class MailLinkReaderTests
{
    [TestCase("[https://www.example.org/login](https://evil.example/x)", "evil.example", "www.example.org", TestName = "the text is an address")]
    [TestCase("[Sign in at www.example.org now](https://evil.example/x)", "evil.example", "www.example.org", TestName = "the text contains an address")]
    [TestCase("[example.com](https://evil.example/x)", "evil.example", "example.com", TestName = "the text is the name of a server")]
    [TestCase("[**example.com/login**](https://evil.example/x)", "evil.example", "example.com", TestName = "the text is bold")]
    [TestCase("[Sign in](https://Example.org:8443/x)", "example.org", "", TestName = "the text names no server")]
    [TestCase("[readme.md](https://example.org/x)", "example.org", "", TestName = "a file whose ending is a country as well")]
    [TestCase("[invoice.pdf](https://example.org/x)", "example.org", "", TestName = "the name of a file")]
    [TestCase("[jane@www.example.com](https://example.org/x)", "example.org", "", TestName = "a mail address")]
    [TestCase("See https://example.org/x for more.", "example.org", "example.org", TestName = "an address without a text of its own")]
    [TestCase("See <https://example.org/x> for more.", "example.org", "", TestName = "an address in angle brackets")]
    [TestCase("[Shop](https://xn--mller-kva.example/)", "m\u00FCller.example", "", TestName = "a server in the form for the Internet")]
    [TestCase("[Shop](http://3221226219/)", "192.0.2.235", "", TestName = "a server as a single number")]
    public void ALinkIsRead(string body, string server, string namedServer) => Assert.That(MailLinkReader.Find(body), Is.EqualTo(new[] { new MailLink(server, namedServer) }));

    [TestCase("")]
    [TestCase("No link at all, e.g., here.")]
    [TestCase("[Write to us](mailto:jane@example.org)")]
    [TestCase("[Call us](tel:+49123456)")]
    [TestCase("[Up](#top)")]
    [TestCase("[Run](javascript:alert)")]
    public void AnythingElseIsNoLinkToTheWeb(string body) => Assert.That(MailLinkReader.Find(body), Is.Empty);

    [Test]
    public void TheSameLinkCountsOnce() => Assert.That(MailLinkReader.Find("[A](https://example.org/1) and [B](https://example.org/2)"), Has.Count.EqualTo(1));

    [Test]
    public void TheAddressesOfAnHtmlMailAreFound()
    {
        var body = MailHtmlConverter.ToMarkdown("<p>Your parcel waits: <a href=\"https://evil.example/track?id=1\">https://www.example.org/track</a></p>");

        Assert.That(MailLinkReader.Find(body), Is.EqualTo(new[] { new MailLink("evil.example", "www.example.org") }));
    }

    [Test]
    public void ATextWhichNestsTooDeeplyStillGivesItsAddresses()
    {
        var body = $"{new string('>', 5_000)} [Sign in](https://evil.example/x)";

        Assert.That(MailLinkReader.Find(body).Select(link => link.Server), Is.EqualTo(new[] { "evil.example" }));
    }

    [TestCase("https://eur01.safelinks.protection.outlook.com/?url=https%3A%2F%2Fwww.example.org%2Flogin%3Fa%3D1&data=05", "https://www.example.org/login?a=1")]
    [TestCase("https://urldefense.com/v3/__https://www.example.org/login__;!!abc$", "https://www.example.org/login")]
    [TestCase("https://urldefense.proofpoint.com/v2/url?u=https-3A__www.example.org_login&d=Dw", "https://www.example.org/login")]
    [TestCase("https://linkprotect.cudasvc.com/url?a=https%3a%2f%2fwww.example.org%2flogin&c=E", "https://www.example.org/login")]
    public void TheAddressBehindAProtectionServiceCounts(string address, string original) => Assert.That(MailLinkProtection.Unwrap(address), Is.EqualTo(original));

    [TestCase("https://evil.example/?url=https%3A%2F%2Fwww.example.org")]
    [TestCase("https://safelinks.protection.outlook.com.evil.example/?url=https%3A%2F%2Fwww.example.org")]
    [TestCase("https://eur01.safelinks.protection.outlook.com/?data=05")]
    [TestCase("https://urldefense.com/v3/nothing")]
    public void AnyOtherAddressStaysAsItIs(string address) => Assert.That(MailLinkProtection.Unwrap(address), Is.EqualTo(address));
}