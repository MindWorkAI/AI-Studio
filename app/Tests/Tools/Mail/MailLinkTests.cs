using AIStudio.Tools;
using AIStudio.Tools.Mail;

using Markdig.Syntax;
using Markdig.Syntax.Inlines;

using Markdown = AIStudio.Tools.Markdown;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks what AI Studio tells the user about a link of a mail before it opens it.
/// </summary>
/// <remarks>
/// MarkdownRenderingTests check that such a link has no address which the window could open by itself.
/// </remarks>
[TestFixture]
public sealed class MailLinkTests
{
    [TestCase("https://example.org", "example.org", "https://example.org/")]
    [TestCase("HTTPS://Example.ORG:8080/a?b=1#c", "example.org:8080", "https://example.org:8080/a?b=1#c")]
    [TestCase("https://known.example@example.org/a", "example.org", "https://known.example@example.org/a")]
    [TestCase("https://known.example:443@example.org/a", "example.org", "https://known.example:443@example.org/a")]
    [TestCase("https://größe.example/日本", "xn--gre-6ka8i.example", "https://xn--gre-6ka8i.example/%E6%97%A5%E6%9C%AC")]
    [TestCase("https://gro\u0308ße.example/", "xn--gre-6ka8i.example", "https://xn--gre-6ka8i.example/")]
    [TestCase("https://b\u0430nk.example/a", "xn--bnk-6cd.example", "https://xn--bnk-6cd.example/a")]
    [TestCase("https://example.org/\u202Egnp.exe", "example.org", "https://example.org/%E2%80%AEgnp.exe")]
    [TestCase("https://example.org/r?to=https%3A%2F%2Fknown.example%2F&id=%7Ea", "example.org", "https://example.org/r?to=https%3A%2F%2Fknown.example%2F&id=~a")]
    [TestCase("https://[2001:db8::1]:8443/a", "[2001:db8::1]:8443", "https://[2001:db8::1]:8443/a")]
    public void ALinkToTheWebNamesItsServer(string address, string expectedName, string expectedAddress)
    {
        Assert.That(MailLinkTarget.TryCreate(address), Is.EqualTo(new MailLinkTarget(MailLinkKind.WEB, expectedName, expectedAddress)));
    }

    [TestCase("MailTo:erika.musterfrau@example.org?subject=Größe%20A", MailLinkKind.MAIL, "erika.musterfrau@example.org", "mailto:erika.musterfrau@example.org?subject=Gr%C3%B6%C3%9Fe%20A")]
    [TestCase("mailto:erika@example.org,%20zo%C3%AB@example.org", MailLinkKind.MAIL, "erika@example.org, zoë@example.org", "mailto:erika@example.org,%20zo%C3%AB@example.org")]
    [TestCase("mailto:erika@example.org%0D%0Aknown@example.org", MailLinkKind.MAIL, "erika@example.org known@example.org", "mailto:erika@example.org%0D%0Aknown@example.org")]
    [TestCase("tel:+49\u202E 0000", MailLinkKind.PHONE, "+49 0000", "tel:+49%E2%80%AE%200000")]
    public void AnyOtherLinkNamesWhomItReaches(string address, MailLinkKind expectedKind, string expectedName, string expectedAddress)
    {
        Assert.That(MailLinkTarget.TryCreate(address), Is.EqualTo(new MailLinkTarget(expectedKind, expectedName, expectedAddress)));
    }

    [TestCase("https://")]
    [TestCase("https://exa mple.org/")]
    [TestCase(@"https://example.org\@known.example/a")]
    [TestCase("https:example.org/a")]
    [TestCase("https://_\u0430/")]
    [TestCase("mailto:")]
    [TestCase("mailto:?subject=Angebot")]
    [TestCase("javascript:alert(1)")]
    [TestCase("file:///etc/hosts")]
    [TestCase("/local/file?path=x")]
    [TestCase("")]
    public void NobodyCanTellWhereAnyOtherAddressLeads(string address) => Assert.That(MailLinkTarget.TryCreate(address), Is.Null);

    [Test]
    public void EveryLinkOfAMailAsksFirst()
    {
        var document = Markdig.Markdown.Parse("[**Offer**](https://example.org/a), https://example.org/b, <info@example.org>, ![Plan](https://example.org/plan.png), [Zoë][1], [no target](https://exa&#9;mple.org) and [up](#top)\n\n[1]: tel:+490000000", Markdown.MAIL_MARKDOWN_PIPELINE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(document.Descendants<MailLinkInline>().Select(link => $"{PlainFileExport.ToPlainText(link)}: {link.Target.Address}"), Is.EqualTo(new[]
            {
                "Offer: https://example.org/a",
                "https://example.org/b: https://example.org/b",
                "info@example.org: mailto:info@example.org",
                "Plan (example.org): https://example.org/plan.png",
                "Zoë: tel:+490000000",
            }));

            Assert.That(document.Descendants<LinkInline>().Select(link => link.Url), Is.EqualTo(new[] { "#top" }), "A jump within the mail opens nothing.");
            Assert.That(PlainFileExport.ToPlainText(document), Does.Contain("Zoë, no target and up"));
        }
    }

    [Test]
    public void TheLinesOfAPlainTextMailStayLines()
    {
        var document = Markdig.Markdown.Parse("Viele Grüße\nErika Musterfrau\nKosten: $5 und $6", Markdown.MAIL_MARKDOWN_PIPELINE);

        Assert.That(document.Descendants<LineBreakInline>().Select(lineBreak => lineBreak.IsHard), Is.EqualTo(new[] { true, true }));
    }
}