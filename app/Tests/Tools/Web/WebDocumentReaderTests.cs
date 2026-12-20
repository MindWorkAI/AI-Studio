using AIStudio.Tools;
using AIStudio.Tools.Web;

namespace AIStudio.Tests.Tools.Web;

/// <summary>
/// Checks what the model learns when the text of a document from the web cannot be read.
/// </summary>
[TestFixture]
public sealed class WebDocumentReaderTests
{
    [TestCase(FileExtractionErrorCode.FILE_NOT_FOUND)]
    [TestCase(FileExtractionErrorCode.FILE_NOT_READABLE)]
    [TestCase(FileExtractionErrorCode.FILE_LOCKED)]
    [TestCase(FileExtractionErrorCode.INTERNAL)]
    [TestCase(FileExtractionErrorCode.UNKNOWN)]
    public void AFailureNeverHandsTheModelThePathOfTheTemporaryFile(FileExtractionErrorCode errorCode)
    {
        // Such as when a virus scanner removed the file before the runtime opened it:
        const string PATH = @"C:\Users\someone\AppData\Roaming\com.github.mindwork-ai.ai-studio\data\tmp\0123456789abcdef";
        var extraction = FileExtractionResult.Failed(errorCode, $"The file does not exist: '{PATH}'.");

        var failure = WebDocumentReader.DescribeFailure(extraction);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(failure, Does.Not.Contain(PATH), "The path names the data directory and the user name of this computer.");
            Assert.That(failure, Does.Not.Contain("someone"));
        }
    }

    [TestCase(FileExtractionErrorCode.UNSUPPORTED, true)]
    [TestCase(FileExtractionErrorCode.EXECUTABLE_REJECTED, true)]
    [TestCase(FileExtractionErrorCode.PACKAGE_TOO_LARGE, true)]
    [TestCase(FileExtractionErrorCode.FILE_TOO_LARGE, true)]
    [TestCase(FileExtractionErrorCode.PDF_ENCRYPTED, true)]
    [TestCase(FileExtractionErrorCode.NO_TEXT_EXTRACTED, true)]
    [TestCase(FileExtractionErrorCode.NOT_A_VALID_PDF, true)]
    [TestCase(FileExtractionErrorCode.FILE_NOT_FOUND, false)]
    [TestCase(FileExtractionErrorCode.INTERNAL, false)]
    [TestCase(FileExtractionErrorCode.TIMEOUT, false)]
    public void OnlyAFailureOfTheDocumentItselfCountsAsAnUnreadableDocument(FileExtractionErrorCode errorCode, bool expected)
    {
        // A scanned PDF is what documents of the web bring along; a failure of the runtime or the disk is something going wrong:
        Assert.That(WebDocumentReader.IsFailureOfTheDocument(errorCode), Is.EqualTo(expected));
    }

    [Test]
    public void AnOfficeDocumentTooLargeToUnpackIsNamedAsSuch()
    {
        // The code as the runtime sends it:
        var code = new ContentStreamErrorDetails { Code = "PACKAGE_TOO_LARGE" }.ParsedCode;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(code, Is.EqualTo(FileExtractionErrorCode.PACKAGE_TOO_LARGE));
            Assert.That(code.IsPermanentIndexingFailure, Is.True, "The same file fails the same way on every run.");
            Assert.That(WebDocumentReader.DescribeFailure(FileExtractionResult.Failed(code, null)), Does.Contain("memory"), "Without its own text, the model only learns that the document could not be read.");
        }
    }

    [Test]
    public void AFileTooLargeToReadAtOnceIsNamedAsSuch()
    {
        // The code as the runtime sends it for an HTML file larger than Pandoc may read:
        var code = new ContentStreamErrorDetails { Code = "FILE_TOO_LARGE" }.ParsedCode;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(code, Is.EqualTo(FileExtractionErrorCode.FILE_TOO_LARGE));
            Assert.That(code.IsPermanentIndexingFailure, Is.True, "The same file fails the same way on every run.");
            Assert.That(WebDocumentReader.DescribeFailure(FileExtractionResult.Failed(code, null)), Does.Contain("too large"), "Without its own text, the model only learns that the document could not be read.");
        }
    }
}