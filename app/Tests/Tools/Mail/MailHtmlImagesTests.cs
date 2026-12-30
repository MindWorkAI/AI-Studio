using AIStudio.Tools.Mail;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks which images of a mail AI Studio finds, and that none gets into the text unless the user asked for it.
/// </summary>
/// <remarks>
/// Everything from tracker.example.net in the fixture is an address nobody may ever ask, since a
/// mail program shows nothing of it, or since AI Studio does not support that way to show an image.
/// </remarks>
[TestFixture]
public sealed class MailHtmlImagesTests
{
    private const string LOGO = "cid:logo%40example.net";
    private const string CHART = "https://images.example.net/chart.png?reader=4711&size=2";
    private const string SHOWN_LOGO = "data:image/png;base64,TE9HTw==";
    private const string SHOWN_CHART = "data:image/png;base64,Q0hBUlQ=";

    private static readonly string HTML = MailFixtures.Load("images-and-attachments.eml").HtmlBody!;

    [Test]
    public void OnlyImagesTheReaderWouldSeeAreFound()
    {
        Assert.That(MailHtmlConverter.FindImages(HTML), Is.EqualTo(new MailImageReference[]
        {
            new(MailImageKind.EMBEDDED, LOGO),
            new(MailImageKind.WEB, CHART),
            new(MailImageKind.WEB, "https://images.example.net/picture.png"),
            new(MailImageKind.EMBEDDED, "cid:drawing@example.net"),
            new(MailImageKind.EMBEDDED, "cid:forged@example.net"),
            new(MailImageKind.EMBEDDED, "data:image/gif;base64,R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7"),
        }));
    }

    [Test]
    public void WithoutTheConsentOfTheUserNoImageIsLeft()
    {
        var markdown = MailHtmlConverter.ToMarkdown(HTML);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(markdown, Does.Contain("Der Bericht für das dritte Quartal liegt bei"));
            Assert.That(markdown, Does.Contain("https://example.org/bericht"));
            Assert.That(markdown, Does.Not.Contain("images.example.net"));
            Assert.That(markdown, Does.Not.Contain("cid:"));
            Assert.That(markdown, Does.Not.Contain("data:"));
            Assert.That(markdown, Does.Not.Contain("Umsatz je Monat"));
        }
    }

    [Test]
    public void OnlyTheImagesTheUserAskedForAreShown()
    {
        var markdown = MailHtmlConverter.ToMarkdown(HTML, new Dictionary<string, string> { [LOGO] = SHOWN_LOGO });
        using (Assert.EnterMultipleScope())
        {
            Assert.That(markdown.Split(SHOWN_LOGO), Has.Length.EqualTo(3), "The mail shows the logo twice.");
            Assert.That(markdown, Does.Contain($"![Noch einmal das Logo]({SHOWN_LOGO}"));
            Assert.That(markdown, Does.Not.Contain("images.example.net"));
            Assert.That(markdown, Does.Not.Contain("srcset"));
            Assert.That(markdown, Does.Not.Contain("cid:"));
        }
    }

    [Test]
    public void AnImageFromTheWebKeepsItsPlaceButNotItsAddress()
    {
        var markdown = MailHtmlConverter.ToMarkdown(HTML, new Dictionary<string, string> { [CHART] = SHOWN_CHART });
        using (Assert.EnterMultipleScope())
        {
            Assert.That(markdown, Does.Contain($"![Umsatz je Monat]({SHOWN_CHART}"));
            Assert.That(markdown, Does.Not.Contain("reader=4711"));
        }
    }

    [Test]
    public void ADescriptionCannotEndTheImageAndBeginAnother()
    {
        var markdown = MailHtmlConverter.ToMarkdown(HTML, new Dictionary<string, string> { [LOGO] = SHOWN_LOGO });
        Assert.That(markdown, Does.Not.Contain("](https://tracker.example.net/description.png"));
    }

    /// <remarks>
    /// A mail of a few kilobytes must not take up gigabytes once its images are shown.
    /// </remarks>
    [Test]
    public void AnImageWhichRepeatsWithoutEndStopsAtTheLimit()
    {
        var image = "data:image/png;base64," + new string('A', 1024 * 1024);
        var html = string.Concat(Enumerable.Repeat("""<p><img src="cid:logo" alt="Logo"></p>""", 500));
        var markdown = MailHtmlConverter.ToMarkdown(html, new Dictionary<string, string> { ["cid:logo"] = image });
        Assert.That(markdown, Has.Length.InRange(31 * 1024 * 1024, 33 * 1024 * 1024));
    }

    [TestCase("""<img src="cid:logo">""", true)]
    [TestCase("""<img src="CID:logo" width="100%">""", true)]
    [TestCase("""<img src="cid:logo" width="10" height="10">""", true)]
    [TestCase("""<img src="cid:logo" style="width:0.5em">""", true)]
    [TestCase("""<img src="cid:logo" width="1">""", false)]
    [TestCase("""<img src="cid:logo" height="0">""", false)]
    [TestCase("""<img src="cid:logo" style="height: 1px">""", false)]
    [TestCase("""<img src="cid:logo" hidden>""", false)]
    [TestCase("""<img src="file:///etc/hosts">""", false)]
    [TestCase("""<img src="images/logo.png">""", false)]
    [TestCase("""<img src="//images.example.net/logo.png">""", false)]
    [TestCase("""<img src="javascript:alert(1)">""", false)]
    [TestCase("""<img alt="Logo">""", false)]
    public void AnImageCountsOnlyWhenItCanBeSeen(string html, bool isFound) => Assert.That(MailHtmlConverter.FindImages(html), Has.Count.EqualTo(isFound ? 1 : 0));
}