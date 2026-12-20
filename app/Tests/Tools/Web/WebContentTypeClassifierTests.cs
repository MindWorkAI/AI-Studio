using AIStudio.Tools.Web;

namespace AIStudio.Tests.Tools.Web;

/// <summary>
/// Checks which responses the web page retrieval reads, and whether it reads them as a page or
/// as the text of a document.
/// </summary>
/// <remarks>
/// Both directions matter. A text format classified as unreadable is what the read web page tool
/// used to fail on — plain text and JSON above all, which research runs into constantly. A binary
/// format classified as text would reach the model as noise, and an HTML page classified as text
/// would reach it as raw markup, navigation and scripts included.
/// </remarks>
[TestFixture]
public sealed class WebContentTypeClassifierTests
{
    [TestCase("text/html")]
    [TestCase("application/xhtml+xml")]
    [TestCase("TEXT/HTML")]
    [TestCase("")]
    [TestCase("  ")]
    public void PagesAreReadAsHtml(string mediaType)
    {
        Assert.That(WebContentTypeClassifier.Classify(mediaType), Is.EqualTo(WebContentKind.HTML_PAGE), "A page has to go through the HTML extraction, and a server leaving the type out is almost always serving a page.");
    }

    [TestCase("text/plain")]
    [TestCase("text/markdown")]
    [TestCase("text/csv")]
    [TestCase("text/xml")]
    [TestCase("application/json")]
    [TestCase("Application/JSON")]
    [TestCase("application/problem+json")]
    [TestCase("application/ld+json")]
    [TestCase("application/xml")]
    [TestCase("application/rss+xml")]
    [TestCase("application/atom+xml")]
    [TestCase("application/x-ndjson")]
    [TestCase("application/javascript")]
    [TestCase("application/yaml")]
    [TestCase("application/toml")]
    public void TextFormatsAreReadAsTheyStand(string mediaType)
    {
        Assert.That(WebContentTypeClassifier.Classify(mediaType), Is.EqualTo(WebContentKind.TEXT_DOCUMENT), "A text format has to be readable, and its text has to reach the model unchanged instead of being parsed as HTML.");
    }

    [TestCase("application/pdf")]
    [TestCase("application/octet-stream")]
    [TestCase("application/zip")]
    [TestCase("image/png")]
    [TestCase("image/svg+xml")]
    [TestCase("video/mp4")]
    [TestCase("audio/mpeg")]
    public void BinaryFormatsAreRefused(string mediaType)
    {
        Assert.That(WebContentTypeClassifier.Classify(mediaType), Is.Null, "Binary content decoded as text is noise to a model, and it has to be refused before its body is downloaded. The +xml suffix counts for application types only, which keeps an SVG image out.");
    }

    [TestCase("application/pdf", "https://intranet.example.org/download?id=7")]
    [TestCase("application/octet-stream", "https://intranet.example.org/download?id=7")]
    [TestCase("application/vnd.openxmlformats-officedocument.wordprocessingml.document", "https://intranet.example.org/travel")]
    [TestCase("application/zip", "https://intranet.example.org/files/travel.docx")]
    [TestCase("application/x-msdownload", "https://intranet.example.org/files/travel.pdf")]
    [TestCase("", "https://intranet.example.org/files/travel%20guideline.pdf")]
    [TestCase("", "https://intranet.example.org/files/budget.xlsb")]
    public void ResponsesWhichMayHoldADocumentGoToTheRuntime(string mediaType, string finalUrl)
    {
        Assert.That(WebContentTypeClassifier.IsDocumentCandidate(mediaType, new Uri(finalUrl)), Is.True, "The runtime decides by the content; a server often declares a document as octet-stream or as the archive it is inside.");
    }

    [TestCase("text/html", "https://intranet.example.org/files/travel.pdf")]
    [TestCase("image/png", "https://intranet.example.org/files/travel.pdf")]
    [TestCase("video/mp4", "https://intranet.example.org/files/talk")]
    [TestCase("application/zip", "https://intranet.example.org/files/archive.zip")]
    [TestCase("application/x-msdownload", "https://intranet.example.org/files/setup.exe")]
    [TestCase("", "https://intranet.example.org/travel")]
    public void ResponsesWhichHoldNoDocumentAreNotDownloadedAsOne(string mediaType, string finalUrl)
    {
        Assert.That(WebContentTypeClassifier.IsDocumentCandidate(mediaType, new Uri(finalUrl)), Is.False, "A page stays a page, and an image, an archive, or a program would cost up to the size limit of documents before the runtime refused it.");
    }

    [TestCase("/files/travel.pdf", true)]
    [TestCase("/files/TRAVEL.PDF", true)]
    [TestCase("/files/travel.docx", true)]
    [TestCase("/files/travel.odt", true)]
    [TestCase("/files/slides.pptx", true)]
    [TestCase("/files/slides.odp", true)]
    [TestCase("/files/budget.xlsx", true)]
    [TestCase("/files/budget.xlsb", true)]
    [TestCase("/files/budget.ods", true)]
    [TestCase("/files/travel%20guideline.pdf", true)]
    [TestCase("/files/travel.doc", false)]
    [TestCase("/files/slides.ppt", false)]
    [TestCase("/files/photo.png", false)]
    [TestCase("/files/setup.exe", false)]
    [TestCase("/files/travel", false)]
    public void TheFileNameNamesADocumentWhichTheRuntimeReads(string path, bool expected)
    {
        Assert.That(WebContentTypeClassifier.NamesDocument(path), Is.EqualTo(expected), "The extensions are those of the attachments of the chat; the legacy binary Word and PowerPoint formats have no reader.");
    }

    [TestCase("Travel guideline.PDF", "https://intranet.example.org/download?id=7", "application/octet-stream", ".pdf")]
    [TestCase(null, "https://intranet.example.org/files/budget.xlsx", "application/octet-stream", ".xlsx")]
    [TestCase(null, "https://intranet.example.org/files/travel%20guideline.docx", "application/zip", ".docx")]
    [TestCase("readme.txt", "https://intranet.example.org/files/report.pdf", "application/pdf", ".pdf")]
    [TestCase(null, "https://arxiv.org/pdf/1706.03762v7", "application/pdf; charset=binary", ".pdf")]
    [TestCase(null, "https://intranet.example.org/download?id=7", "application/vnd.oasis.opendocument.text", ".odt")]
    [TestCase(null, "https://intranet.example.org/download?id=7", "application/octet-stream", null)]
    [TestCase("archive.zip", "https://intranet.example.org/download?id=7", "application/zip", null)]
    public void TheExtensionOfAKeptDocumentComesFromItsNameItsAddressOrItsMediaType(string? fileName, string finalUrl, string mediaType, string? expected)
    {
        Assert.That(WebContentTypeClassifier.FindDocumentExtension(fileName, new Uri(finalUrl), mediaType), Is.EqualTo(expected), "Only an extension which names a document counts; without one, the chat could not tell the document from another file.");
    }
}