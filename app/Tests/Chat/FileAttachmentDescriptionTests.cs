using AIStudio.Chat;
using AIStudio.Tests.Tools.Security;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks what the AI learns about an attachment besides its content: the path of a file of the user, but never a
/// path in the data directory of AI Studio, which holds nothing for the AI but the user name of the system.
/// </summary>
/// <remarks>
/// Only paths are compared, so no file needs to exist.
/// </remarks>
[TestFixture]
public sealed class FileAttachmentDescriptionTests
{
    private static readonly string DATA_DIRECTORY = Path.Join(Path.GetTempPath(), "ai-studio-descriptions", "data");

    private static readonly string CHAT_ATTACHMENTS = Path.Join(DATA_DIRECTORY, "tempChats", Guid.NewGuid().ToString(), "attachments");

    [Test]
    public void AFileOfTheUserGoesWithItsPath()
    {
        var path = Path.Join(Path.GetTempPath(), "ai-studio-descriptions", "Projects", "Apollo", "Plan.docx");
        var attachment = new FileAttachment(FileAttachmentType.DOCUMENT, "Plan.docx", path, 1);

        Assert.That(attachment.DescribeForAI(DATA_DIRECTORY).Unfiltered, Is.EqualTo($"File path: {path}"), "The folders of the user may tell the AI something, such as the project.");
    }

    [Test]
    public void ATranscriptGoesWithItsNameAndItsMediaFile()
    {
        var path = Path.Join(CHAT_ATTACHMENTS, "transcripts", "Interview-0001.md");
        var transcript = new ManagedTranscriptAttachment("Interview-0001.md", path, 1, "Interview ä ß 日本.mp4", false);

        var description = transcript.DescribeForAI(DATA_DIRECTORY).Unfiltered;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(description, Is.EqualTo("File name: Interview-0001.md\nTranscribed from: Interview ä ß 日本.mp4"));
            Assert.That(description, Does.Not.Contain(DATA_DIRECTORY), "The path holds the user name of the system.");
        }
    }

    [Test]
    public void AStagedTranscriptGoesWithoutItsPathAsWell()
    {
        var path = Path.Join(DATA_DIRECTORY, "tmp", Guid.NewGuid().ToString("N"), "Interview-0001.md");
        var transcript = new ManagedTranscriptAttachment("Interview-0001.md", path, 1, "Interview.mp4", true);

        Assert.That(transcript.DescribeForAI(DATA_DIRECTORY).Unfiltered, Does.Not.Contain(DATA_DIRECTORY));
    }

    [Test]
    public void ATranscriptWhichAChatTemplateNamesAsAnOrdinaryFileGoesWithoutItsPath()
    {
        var path = Path.Join(CHAT_ATTACHMENTS, "transcripts", "Interview-0001.md");
        var attachment = new FileAttachment(FileAttachmentType.DOCUMENT, "Interview-0001.md", path, 1);

        Assert.That(attachment.DescribeForAI(DATA_DIRECTORY).Unfiltered, Is.EqualTo("File name: Interview-0001.md"), "Where the file lies decides, not its type.");
    }

    [Test]
    public void ADocumentFromTheWebGoesWithItsAddress()
    {
        var path = Path.Join(CHAT_ATTACHMENTS, "web-documents", "Paper-0001.pdf");
        var document = new ManagedWebDocumentAttachment("Paper-0001.pdf", path, 1, "https://example.org/paper.pdf", "Paper", false);

        Assert.That(document.DescribeForAI(DATA_DIRECTORY).Unfiltered, Is.EqualTo("File name: Paper-0001.pdf\nLoaded by the AI from: https://example.org/paper.pdf"));
    }
}