using System.Text;

using AIStudio.Tools.Mail;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks which images AI Studio shows of a mail, and how many of them.
/// </summary>
[TestFixture]
public sealed class MailImagesTests
{
    private static readonly HashSet<MailImageKind> ALL_KINDS = [..Enum.GetValues<MailImageKind>()];

    [TestCase(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00 }, "image/png")]
    [TestCase(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, "image/jpeg")]
    [TestCase(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x37, 0x61 }, "image/gif")]
    [TestCase(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 }, "image/gif")]
    [TestCase(new byte[] { 0x52, 0x49, 0x46, 0x46, 0x1A, 0x00, 0x00, 0x00, 0x57, 0x45, 0x42, 0x50 }, "image/webp")]
    [TestCase(new byte[] { 0x52, 0x49, 0x46, 0x46, 0x1A, 0x00, 0x00, 0x00, 0x57, 0x41, 0x56, 0x45 }, null)]
    [TestCase(new byte[] { 0x52, 0x49, 0x46, 0x46 }, null)]
    [TestCase(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, null)]
    [TestCase(new byte[0], null)]
    public void TheContentTellsTheKindOfAnImage(byte[] content, string? expectedMediaType) => Assert.That(RasterImageSignature.ReadMediaType(content), Is.EqualTo(expectedMediaType));

    [TestCase("<svg xmlns=\"http://www.w3.org/2000/svg\"/>")]
    [TestCase("<html><body>Übersicht 日本</body></html>")]
    [TestCase("BM6")]
    public void WhatIsNoPictureStaysAway(string content)
    {
        var image = Embedded("cid:bild");
        var images = new MailImages([image]);
        images.Add(image, Encoding.UTF8.GetBytes(content));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(images.GetLoaded(ALL_KINDS), Is.Empty);
            Assert.That(images.CountIssues(ALL_KINDS, MailImageIssue.NOT_SUPPORTED), Is.EqualTo(1));
            Assert.That(images.GetMissing(MailImageKind.EMBEDDED), Is.Empty, "Trying again would change nothing.");
        }
    }

    [Test]
    public void OnlyTheImagesFromTheChosenPlacesAreShown()
    {
        var embeddedImage = Embedded("cid:übersicht-日本");
        var webImage = new MailImageReference(MailImageKind.WEB, "https://images.example.net/chart.png");
        var images = new MailImages([embeddedImage, webImage]);
        images.Add(embeddedImage, CreatePng(20));
        images.Add(webImage, CreatePng(20));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(images.GetLoaded(ALL_KINDS), Has.Count.EqualTo(2));
            Assert.That(images.GetLoaded(new HashSet<MailImageKind> { MailImageKind.EMBEDDED }).Keys, Is.EqualTo(new[] { embeddedImage.Source }));
            Assert.That(images.GetLoaded(new HashSet<MailImageKind>()), Is.Empty);
            Assert.That(images.GetLoaded(ALL_KINDS)[embeddedImage.Source], Is.EqualTo($"data:image/png;base64,{Convert.ToBase64String(CreatePng(20))}"));
        }
    }

    [Test]
    public void AnImageBeyondItsLimitStaysAway()
    {
        var images = new MailImages([Embedded("cid:0"), Embedded("cid:1")]);
        images.Add(Embedded("cid:0"), CreatePng(MailImages.MAX_IMAGE_BYTES));
        images.Add(Embedded("cid:1"), CreatePng(MailImages.MAX_IMAGE_BYTES + 1));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(images.GetLoaded(ALL_KINDS).Keys, Is.EqualTo(new[] { "cid:0" }));
            Assert.That(images.CountIssues(ALL_KINDS, MailImageIssue.TOO_LARGE), Is.EqualTo(1));
        }
    }

    [Test]
    public void AllImagesTogetherHaveALimit()
    {
        const int COUNT = MailImages.MAX_TOTAL_BYTES / MailImages.MAX_IMAGE_BYTES + 1;
        var images = AddImages(COUNT, MailImages.MAX_IMAGE_BYTES);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(images.GetLoaded(ALL_KINDS), Has.Count.EqualTo(COUNT - 1));
            Assert.That(images.CountIssues(ALL_KINDS, MailImageIssue.TOO_LARGE), Is.EqualTo(1));
            Assert.That(images.HasRoomFor(1), Is.False);
        }
    }

    [Test]
    public void TheNumberOfImagesHasALimit()
    {
        var images = AddImages(MailImages.MAX_IMAGES + 3, 20);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(images.GetLoaded(ALL_KINDS), Has.Count.EqualTo(MailImages.MAX_IMAGES));
            Assert.That(images.CountIssues(ALL_KINDS, MailImageIssue.TOO_LARGE), Is.EqualTo(3));
        }
    }

    [TestCase("data:image/gif;base64,R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7", true)]
    [TestCase("DATA:image/svg+xml;charset=utf-8;BASE64,R0lG ODlh\r\nAQABAA", true)]
    [TestCase("data:;base64,R0lGODlhAQABAIAAAAAAAP%2F%2F%2FyH5BA%3D%3D", true)]
    [TestCase("data:image/svg+xml;base64,PHN2Zy8+", false)]
    [TestCase("data:image/svg+xml,%3Csvg%2F%3E", false)]
    [TestCase("data:image/gif;base64,R0lGODlh!", false)]
    [TestCase("data:image/gif;base64,", false)]
    [TestCase("data:image/gif", false)]
    public void AnImageWithinTheHtmlIsReadWithoutTheServer(string source, bool isShown)
    {
        var images = new MailImages([Embedded(source)]);
        MailEmbeddedImages.ReadFromHtml(images);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(images.GetLoaded(ALL_KINDS).Values, isShown ? Has.One.StartsWith("data:image/gif;base64,R0lGODlhAQABA") : Is.Empty);
            Assert.That(images.GetMissing(MailImageKind.EMBEDDED), Is.Empty);
        }
    }

    private static MailImages AddImages(int count, int bytesPerImage)
    {
        var references = Enumerable.Range(0, count).Select(number => Embedded($"cid:{number}")).ToList();
        var images = new MailImages(references);
        foreach (var reference in references)
            images.Add(reference, CreatePng(bytesPerImage));

        return images;
    }

    private static MailImageReference Embedded(string source) => new(MailImageKind.EMBEDDED, source);

    private static byte[] CreatePng(int length)
    {
        var content = new byte[length];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(content, 0);
        return content;
    }
}