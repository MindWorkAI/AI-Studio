using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Settings;
using AIStudio.Tools;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks that a document the AI loaded from the web is kept by its chat like a transcript: stored, moved, copied, and
/// deleted together with the chat, in a folder of its own.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class ManagedWebDocumentAttachmentTests
{
    private const string ADDRESS = "https://example.org/papers/attention.pdf";

    private string? previousDataDirectory;
    private string testDirectory = string.Empty;

    [SetUp]
    public async Task PrepareDataDirectory()
    {
        // The data directory is static state of the whole application, which is why this fixture does not run alongside others:
        this.previousDataDirectory = SettingsManager.DataDirectory;
        this.testDirectory = Path.Combine(Path.GetTempPath(), $"ai-studio-web-documents-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this.testDirectory);
        SettingsManager.DataDirectory = this.testDirectory;
        WorkspaceBehaviour.TestDataDirectory = this.testDirectory;

        // Read Web Page stages its documents in the temporary folder below the data directory:
        TemporaryFiles.Initialize(this.testDirectory, NullLogger.Instance);

        await WorkspaceBehaviour.ForceReloadWorkspaceTreeAsync();
    }

    [TearDown]
    public void RemoveDataDirectory()
    {
        SettingsManager.DataDirectory = this.previousDataDirectory;
        WorkspaceBehaviour.TestDataDirectory = null;
        TemporaryFiles.Initialize(TestHost.DATA_DIRECTORY, NullLogger.Instance);

        // Whoever reads the cache next must not get the chats of this test:
        WorkspaceBehaviour.InvalidateWorkspaceTreeCache();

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
    public void ADownloadedDocumentIsStagedUnderItsTitle()
    {
        var download = Path.Combine(this.testDirectory, "download");
        File.WriteAllText(download, "%PDF-1.7 attention");

        var staged = ManagedWebDocumentAttachment.CreateStaged(download, ".pdf", ADDRESS, "Attention is all you need.PDF");
        var folder = Path.GetRelativePath(this.testDirectory, staged.FilePath).Split(Path.DirectorySeparatorChar)[0];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(File.Exists(download), Is.False, "The download is moved, not copied.");
            Assert.That(staged.IsStaged, Is.True);
            Assert.That(staged.FileName, Is.EqualTo("Attention is all you need.pdf"), "A title which is a file name names its file with one extension.");
            Assert.That(folder, Is.EqualTo(TemporaryFiles.FOLDER_NAME));
            Assert.That(File.ReadAllText(staged.FilePath), Is.EqualTo("%PDF-1.7 attention"));
            Assert.That(staged.SourceAddress, Is.EqualTo(ADDRESS));
            Assert.That(ManagedAttachment.TryDeleteOwnedFile(staged, Guid.NewGuid()), Is.True, "Nobody would delete a staged document which its chat never takes.");
        }
    }

    [TestCase("report.pdf", ".pdf", "report")]
    [TestCase("report.PDF", ".pdf", "report")]
    [TestCase("Version 2.1 of the guideline", ".pdf", "Version 2.1 of the guideline")]
    [TestCase("report.pdf", ".docx", "report.pdf")]
    [TestCase(".pdf", ".pdf", "document")]
    public void TheTitleOfADocumentNamesItsFile(string title, string extension, string expected)
    {
        Assert.That(ManagedWebDocumentAttachment.NormalizeTitleStem(title, extension), Is.EqualTo(expected), "Only the extension of the file is taken from a title, never a part of the title which merely holds a period.");
    }

    [Test]
    public void AStoredChatBringsItsWebDocumentBack()
    {
        var chatId = Guid.NewGuid();
        var document = this.WriteWebDocument(chatId) with { ProvenanceId = Guid.NewGuid() };
        var chat = new ChatThread { ChatId = chatId, Blocks = [Question(document)] };

        var json = JsonSerializer.Serialize(chat, WorkspaceBehaviour.JSON_OPTIONS);
        var loaded = JsonSerializer.Deserialize<ChatThread>(json, WorkspaceBehaviour.JSON_OPTIONS)!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(json, Does.Contain("\"managed_web_document\""), "The kind is stored with the attachment.");
            Assert.That(json, Does.Not.Contain(this.testDirectory), "A file below the data directory is stored with a path relative to it.");
            Assert.That(loaded.Blocks[0].Content!.FileAttachments.Single(), Is.EqualTo(document), "The chat would otherwise forget where the document came from, and no longer delete its file.");
        }
    }

    [Test]
    public void AWebDocumentStaysOneAtAnotherPlace()
    {
        var document = this.WriteWebDocument(Guid.NewGuid()) with { ProvenanceId = Guid.NewGuid() };

        var moved = document.WithFilePath(Path.Combine(this.testDirectory, "elsewhere.pdf"));
        var normalized = document.Normalize();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(moved, Is.TypeOf<ManagedWebDocumentAttachment>());
            Assert.That(((ManagedWebDocumentAttachment)moved).SourceAddress, Is.EqualTo(ADDRESS));
            Assert.That(moved.ProvenanceId, Is.EqualTo(document.ProvenanceId), "The file holds the same text.");
            Assert.That(normalized, Is.EqualTo(document), "Rebuilt from its path, the document would become an ordinary attachment.");
        }
    }

    [Test]
    public void TheChatDeletesOnlyItsOwnWebDocuments()
    {
        var chatId = Guid.NewGuid();
        var document = this.WriteWebDocument(chatId);

        // The same file in the folder of the transcripts is no web document of the chat:
        var transcriptDirectory = ManagedTranscriptAttachment.GetTranscriptDirectory(Path.Combine(this.testDirectory, "tempChats", chatId.ToString()));
        Directory.CreateDirectory(transcriptDirectory);
        var misplacedPath = Path.Combine(transcriptDirectory, document.FileName);
        File.Copy(document.FilePath, misplacedPath);
        var misplaced = (ManagedWebDocumentAttachment)document.WithFilePath(misplacedPath);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ManagedAttachment.TryDeleteOwnedFile(document, Guid.NewGuid()), Is.False, "Another chat must not delete it.");
            Assert.That(ManagedAttachment.TryDeleteOwnedFile(misplaced, chatId), Is.False, "Each kind has a folder of its own.");
            Assert.That(ManagedAttachment.TryDeleteOwnedFile(document, chatId), Is.True);
            Assert.That(File.Exists(document.FilePath), Is.False);
            Assert.That(File.Exists(misplacedPath), Is.True);
        }
    }

    [Test]
    public async Task StoringTheChatMovesAStagedWebDocumentIntoTheChat()
    {
        // The document reaches the question before the new chat was stored, so it waits in the temporary folder of AI Studio:
        var stagingDirectory = TemporaryFiles.CreateDirectory();
        var stagedPath = Path.Combine(stagingDirectory, $"{Guid.NewGuid():N}.pdf");
        await File.WriteAllTextAsync(stagedPath, "%PDF-1.7 attention");
        var provenanceId = Guid.NewGuid();
        var staged = new ManagedWebDocumentAttachment(Path.GetFileName(stagedPath), stagedPath, new FileInfo(stagedPath).Length, ADDRESS, "Attention: is all you need?", true) { ProvenanceId = provenanceId };
        var chat = new ChatThread { ChatId = Guid.NewGuid(), Name = "Papers", Blocks = [Question(staged)] };

        Assert.That(await WorkspaceBehaviour.StoreChatAsync(chat), Is.True, "The chat could not be stored.");

        var stored = (ManagedWebDocumentAttachment)chat.Blocks[0].Content!.FileAttachments.Single();
        var expectedDirectory = ManagedWebDocumentAttachment.GetWebDocumentDirectory(WorkspaceBehaviour.GetChatDirectory(Guid.Empty, chat.ChatId));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(stored.FilePath, Is.EqualTo(Path.Combine(expectedDirectory, "Attention- is all you need-0001.pdf")), "The name comes from the title, without characters a file system refuses, and keeps the type of the document.");
            Assert.That(File.Exists(stored.FilePath), Is.True);
            Assert.That(File.Exists(stagedPath), Is.False, "The document moves, so there is only one file to own.");
            Assert.That(Directory.Exists(stagingDirectory), Is.False, "Its folder in the temporary folder is gone with it.");
            Assert.That(stored.IsStaged, Is.False);
            Assert.That(stored.ProvenanceId, Is.EqualTo(provenanceId), "The chat sends the text it stored, without reading the file again.");
            Assert.That(stored.SourceAddress, Is.EqualTo(ADDRESS));
            Assert.That(chat.LastWebDocumentNumber, Is.EqualTo(1UL));
        }
    }

    [Test]
    public async Task ACopyOfTheChatGetsAWebDocumentOfItsOwn()
    {
        var chatId = Guid.NewGuid();
        var document = this.WriteWebDocument(chatId) with { ProvenanceId = Guid.NewGuid() };
        var original = new ChatThread { ChatId = chatId, Name = "Papers", LastWebDocumentNumber = 1, Blocks = [Question(document)] };

        var copy = await WorkspaceBehaviour.CopyChatAsync(original, "Copy of Papers");

        var copied = (ManagedWebDocumentAttachment)copy.Blocks[0].Content!.FileAttachments.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(copied.FilePath, Does.StartWith(ManagedWebDocumentAttachment.GetWebDocumentDirectory(WorkspaceBehaviour.GetChatDirectory(Guid.Empty, copy.ChatId))), "Deleting either chat must leave the other whole.");
            Assert.That(File.Exists(copied.FilePath), Is.True);
            Assert.That(copied.ProvenanceId, Is.EqualTo(document.ProvenanceId), "The copy of the file holds the same text.");
            Assert.That(original.Blocks[0].Content!.FileAttachments.Single(), Is.EqualTo(document), "The original keeps its document, with its path.");
            Assert.That(File.Exists(document.FilePath), Is.True);
        }
    }

    /// <summary>
    /// Writes a document where a temporary chat keeps the documents the AI loaded from the web.
    /// </summary>
    /// <param name="chatId">The chat which owns the document.</param>
    /// <returns>The document, as the chat attaches it to a question.</returns>
    private ManagedWebDocumentAttachment WriteWebDocument(Guid chatId)
    {
        var directory = ManagedWebDocumentAttachment.GetWebDocumentDirectory(Path.Combine(this.testDirectory, "tempChats", chatId.ToString()));
        Directory.CreateDirectory(directory);

        var path = Path.Combine(directory, "attention-0001.pdf");
        File.WriteAllText(path, "%PDF-1.7 attention");
        return new ManagedWebDocumentAttachment(Path.GetFileName(path), path, new FileInfo(path).Length, ADDRESS, "attention", false);
    }

    private static ContentBlock Question(FileAttachment attachment) => new()
    {
        ContentType = ContentType.TEXT,
        Role = ChatRole.USER,
        Content = new ContentText { Text = "Summarize the paper.", FileAttachments = [attachment] },
    };
}