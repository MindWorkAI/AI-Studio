using AIStudio.Tools.DocumentSegments;
using AIStudio.Tools.DocumentSegments.Html;
using AIStudio.Tools.DocumentSegments.Latex;

namespace AIStudio.Tests.Tools.DocumentSegments;

/// <summary>
/// Checks how large a document may be for a format which holds it in memory, as the memory of the computer allows.
/// </summary>
[TestFixture]
public sealed class DocumentMemoryBudgetTests
{
    private const long GIGABYTE = 1024 * DocumentMemoryBudget.BYTES_PER_MEGABYTE;

    [TestCase(90, 2, ExpectedResult = 5)]
    [TestCase(55, 2, ExpectedResult = 9)]
    [TestCase(35, 2, ExpectedResult = 14)]
    [TestCase(90, 4, ExpectedResult = 11)]
    [TestCase(55, 4, ExpectedResult = 18)]
    [TestCase(35, 4, ExpectedResult = 29)]
    [TestCase(90, 16, ExpectedResult = 45)]
    [TestCase(55, 16, ExpectedResult = 74)]
    [TestCase(35, 16, ExpectedResult = 117)]
    [TestCase(90, 64, ExpectedResult = 182)]
    [TestCase(55, 64, ExpectedResult = 297)]
    [TestCase(35, 64, ExpectedResult = 468)]
    public long ADocumentMayTakeAQuarterOfTheMemory(int memoryFactor, long gigabytes) => DocumentMemoryBudget.MaxFileSize(memoryFactor, gigabytes * GIGABYTE) / DocumentMemoryBudget.BYTES_PER_MEGABYTE;

    [Test]
    public void ALargeMemoryStillKeepsTheLimitWhichDotNetCanHold()
    {
        Assert.That(DocumentMemoryBudget.MaxFileSize(35, 256 * GIGABYTE), Is.EqualTo(DocumentMemoryBudget.LARGEST_FILE_SIZE), "No string holds more than about a billion characters.");
    }

    [Test]
    public void ATinyMemoryStillAllowsOneMegabyte()
    {
        Assert.That(DocumentMemoryBudget.MaxFileSize(90, 256 * DocumentMemoryBudget.BYTES_PER_MEGABYTE), Is.EqualTo(DocumentMemoryBudget.BYTES_PER_MEGABYTE), "A message must never name a limit of 0 MB.");
    }

    [Test]
    public void AnUnknownMemoryCountsAsASmallRaspberryPi()
    {
        Assert.That(DocumentMemoryBudget.MaxFileSize(90, 0), Is.EqualTo(DocumentMemoryBudget.MaxFileSize(90, 4 * GIGABYTE)));
    }

    [Test]
    public void TheFormatsOfTextFollowTheirMemoryFactors()
    {
        var markdown = new MarkdownSegmentFormat().MaxFileSize!.Value;
        var latex = new LatexSegmentFormat().MaxFileSize!.Value;
        var html = new HtmlSegmentFormat().MaxFileSize!.Value;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(html, Is.LessThanOrEqualTo(markdown), "HtmlAgilityPack takes the most memory per byte.");
            Assert.That(markdown, Is.LessThanOrEqualTo(latex), "The tree of Markdig takes more memory per byte than the parser of LaTeX.");
            Assert.That(html, Is.InRange(DocumentMemoryBudget.BYTES_PER_MEGABYTE, DocumentMemoryBudget.LARGEST_FILE_SIZE));
            Assert.That(DocumentSegmentFormats.For("presentation.pptx")!.MaxFileSize, Is.Null, "An Office document holds its pictures and videos apart from its text, which alone comes into memory.");
        }
    }
}