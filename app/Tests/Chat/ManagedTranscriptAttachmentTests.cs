using AIStudio.Chat;
using AIStudio.Settings;
using AIStudio.Tools;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks which transcript files AI Studio deletes as its own.
/// </summary>
/// <remarks>
/// A transcript carries a full path, which a chat file edited outside the app may point anywhere. AI
/// Studio therefore deletes a file only where it keeps transcripts itself: in the transcript folder of the
/// chat which owns it, or in a folder of its own in the temporary folder of AI Studio. A message from
/// elsewhere, such as the example conversation of a chat template, may name the transcript of another chat.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ManagedTranscriptAttachmentTests
{
    private string? previousDataDirectory;
    private string testDirectory = string.Empty;

    [SetUp]
    public void PrepareDataDirectory()
    {
        // The data directory is static state of the whole application, which is why this fixture does not run alongside others:
        this.previousDataDirectory = SettingsManager.DataDirectory;
        this.testDirectory = Path.Combine(Path.GetTempPath(), $"ai-studio-transcripts-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this.testDirectory);
        SettingsManager.DataDirectory = this.testDirectory;

        // The app sets its temporary folder below the same data directory:
        TemporaryFiles.Initialize(this.testDirectory, NullLogger.Instance);
    }

    [TearDown]
    public void RemoveDataDirectory()
    {
        SettingsManager.DataDirectory = this.previousDataDirectory;
        TemporaryFiles.Initialize(TestHost.DATA_DIRECTORY, NullLogger.Instance);

        try
        {
            Directory.Delete(this.testDirectory, true);
        }
        catch (IOException)
        {
            // A temporary directory we could not remove says nothing about the code under test.
        }
    }

    [Test]
    public async Task AStagedTranscriptIsDeletedTogetherWithItsFolder()
    {
        var transcript = await ManagedTranscriptAttachment.CreateStagedAsync("/Users/person/Kickoff.mp4", "Guten Tag.");
        var folder = Path.GetDirectoryName(transcript.FilePath)!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Path.GetDirectoryName(folder), Is.EqualTo(Path.Combine(this.testDirectory, "tmp")), "The transcript waits in the temporary folder of AI Studio.");
            Assert.That(ManagedAttachment.TryDeleteOwnedFile(transcript, owningChatId: null), Is.True, "A staged transcript belongs to no chat yet.");
            Assert.That(File.Exists(transcript.FilePath), Is.False);
            Assert.That(Directory.Exists(folder), Is.False);
        }
    }

    [Test]
    public void AFileDirectlyInTheTemporaryFolderStays()
    {
        var file = WriteTranscript(Path.Combine(this.testDirectory, "tmp"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ManagedAttachment.TryDeleteOwnedFile(file, owningChatId: null), Is.False, "A staged transcript has a folder of its own.");
            Assert.That(File.Exists(file.FilePath), Is.True);
        }
    }

    [Test]
    public void TheTranscriptOfAWorkspaceChatIsDeleted()
    {
        var chatId = Guid.NewGuid();
        var chatDirectory = Path.Combine(this.testDirectory, "workspaces", Guid.NewGuid().ToString(), chatId.ToString());
        var transcript = WriteTranscript(ManagedTranscriptAttachment.GetTranscriptDirectory(chatDirectory));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ManagedAttachment.TryDeleteOwnedFile(transcript, chatId), Is.True);
            Assert.That(File.Exists(transcript.FilePath), Is.False);
        }
    }

    [Test]
    public void TheTranscriptOfATemporaryChatIsDeleted()
    {
        var chatId = Guid.NewGuid();
        var transcript = WriteTranscript(ManagedTranscriptAttachment.GetTranscriptDirectory(Path.Combine(this.testDirectory, "tempChats", chatId.ToString())));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ManagedAttachment.TryDeleteOwnedFile(transcript, chatId), Is.True);
            Assert.That(File.Exists(transcript.FilePath), Is.False);
        }
    }

    [Test]
    public void TheTranscriptOfAnotherChatStays()
    {
        var workspaceTranscript = WriteTranscript(ManagedTranscriptAttachment.GetTranscriptDirectory(Path.Combine(this.testDirectory, "workspaces", Guid.NewGuid().ToString(), Guid.NewGuid().ToString())));
        var temporaryTranscript = WriteTranscript(ManagedTranscriptAttachment.GetTranscriptDirectory(Path.Combine(this.testDirectory, "tempChats", Guid.NewGuid().ToString())));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ManagedAttachment.TryDeleteOwnedFile(workspaceTranscript, Guid.NewGuid()), Is.False, "A chat made from a template names the transcript of the chat the template came from.");
            Assert.That(ManagedAttachment.TryDeleteOwnedFile(temporaryTranscript, Guid.NewGuid()), Is.False, "The same holds for a chat which was never put into a workspace.");
            Assert.That(ManagedAttachment.TryDeleteOwnedFile(workspaceTranscript, owningChatId: null), Is.False, "Without a chat, only a staged transcript is anybody's to delete.");
            Assert.That(File.Exists(workspaceTranscript.FilePath), Is.True);
            Assert.That(File.Exists(temporaryTranscript.FilePath), Is.True);
        }
    }

    [Test]
    public void AFileInAnotherFolderOfTheChatStays()
    {
        var chatId = Guid.NewGuid();
        var chatDirectory = Path.Combine(this.testDirectory, "workspaces", Guid.NewGuid().ToString(), chatId.ToString());
        var file = WriteTranscript(Path.Combine(chatDirectory, "attachments", "images"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ManagedAttachment.TryDeleteOwnedFile(file, chatId), Is.False, "Only the transcript folder belongs to the transcripts.");
            Assert.That(File.Exists(file.FilePath), Is.True);
        }
    }

    [Test]
    public void AFileOutsideTheDataDirectoryStays()
    {
        var outsideDirectory = Path.Combine(Path.GetTempPath(), $"ai-studio-elsewhere-{Guid.NewGuid():N}");
        try
        {
            var chatId = Guid.NewGuid();
            var file = WriteTranscript(ManagedTranscriptAttachment.GetTranscriptDirectory(Path.Combine(outsideDirectory, "tempChats", chatId.ToString())));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(ManagedAttachment.TryDeleteOwnedFile(file, chatId), Is.False, "The same folders elsewhere belong to somebody else.");
                Assert.That(File.Exists(file.FilePath), Is.True);
            }
        }
        finally
        {
            Directory.Delete(outsideDirectory, true);
        }
    }

    /// <summary>
    /// Writes a transcript into a folder.
    /// </summary>
    /// <param name="directory">Where the transcript goes.</param>
    /// <returns>The transcript, as a chat attaches it to a message.</returns>
    private static ManagedTranscriptAttachment WriteTranscript(string directory)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "meeting-transcript-0001.md");
        File.WriteAllText(path, "# Transcription: meeting.mp4");
        return new ManagedTranscriptAttachment(Path.GetFileName(path), path, new FileInfo(path).Length, "meeting.mp4", false);
    }
}