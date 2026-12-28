using AIStudio.Chat;
using AIStudio.Dialogs;
using AIStudio.Settings;
using AIStudio.Tests.Tools.ImageDescriptions;
using AIStudio.Tools;

using MudBlazor;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks what AI Studio does with a chat which it cannot read, because its file is damaged, or because a newer
/// version stored it.
/// </summary>
/// <remarks>
/// Such a chat stays in the workspace list. The user has to hear why it does not open, and the file has to survive,
/// since a newer version may still open it.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class WorkspaceUnreadableChatTests
{
    private const string DAMAGED_JSON = """{ "chat_id": "00000000-0000-4000-8000-000000000001", "blocks": [ """;
    private const string UNKNOWN_KIND_OF_MESSAGE = """{ "name": "Recordings", "blocks": [ { "role": "AI", "content": { "$type": "video", "text": "A film." } } ] }""";

    private string? previousDataDirectory;
    private string testDirectory = string.Empty;

    [SetUp]
    public async Task PrepareDataDirectory()
    {
        // The data directory is static state of the whole application, see WorkspaceChatStoreTests:
        this.previousDataDirectory = SettingsManager.DataDirectory;
        this.testDirectory = Directory.CreateTempSubdirectory("ai-studio-unreadable-chat-").FullName;
        SettingsManager.DataDirectory = this.testDirectory;
        WorkspaceBehaviour.TestDataDirectory = this.testDirectory;
        await WorkspaceBehaviour.ForceReloadWorkspaceTreeAsync();
    }

    [TearDown]
    public void RemoveDataDirectory()
    {
        SettingsManager.DataDirectory = this.previousDataDirectory;
        WorkspaceBehaviour.TestDataDirectory = null;
        WorkspaceBehaviour.InvalidateWorkspaceTreeCache();
        Directory.Delete(this.testDirectory, true);
    }

    [TestCase(DAMAGED_JSON)]
    [TestCase(UNKNOWN_KIND_OF_MESSAGE)]
    [TestCase("")]
    [TestCase("null")]
    [TestCase("[]")]
    public async Task AnUnreadableChatIsToldApartAndStaysAsItIs(string json)
    {
        var chat = await StoreUnreadableChatAsync("Meeting notes", json);

        var result = await WorkspaceBehaviour.TryLoadChatAsync(chat);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(ChatLoadStatus.UNREADABLE));
            Assert.That(result.Chat, Is.Null);
            Assert.That(result.Exception, json is "null" ? Is.Null : Is.Not.Null, "The log has to say why the chat does not open.");
            Assert.That(await WorkspaceBehaviour.LoadChatAsync(chat), Is.Null);
            Assert.That(await File.ReadAllTextAsync(ThreadPathOf(chat)), Is.EqualTo(json));
        }
    }

    [Test]
    public async Task AReadableChatIsLoaded()
    {
        var chat = await StoreChatAsync("Meeting notes");

        var result = await WorkspaceBehaviour.TryLoadChatAsync(chat);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(ChatLoadStatus.LOADED));
            Assert.That(result.Chat?.Name, Is.EqualTo("Meeting notes"));
        }
    }

    /// <summary>
    /// A chat which was never stored may already have a directory, e.g., for the transcript of a recording.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task AChatWhichIsNotThereIsNotCalledUnreadable(bool hasDirectory)
    {
        var chat = new LoadChat(Guid.Empty, Guid.NewGuid());
        if (hasDirectory)
            Directory.CreateDirectory(DirectoryOf(chat));

        Assert.That(await WorkspaceBehaviour.TryLoadChatAsync(chat), Is.EqualTo(new ChatLoadResult(ChatLoadStatus.NOT_FOUND)));
    }

    /// <summary>
    /// The name lies in a file of its own, so it is known also when nobody can read the chat.
    /// </summary>
    [Test]
    public async Task TheUserHearsWhichChatCannotBeOpened()
    {
        var chat = await StoreUnreadableChatAsync("Größe {0} der Ernte", UNKNOWN_KIND_OF_MESSAGE);
        using var notifications = new NotificationCollector();

        await WorkspaceBehaviour.WarnAboutUnreadableChatAsync(DirectoryOf(chat), null);

        Assert.That(notifications.Warnings, Has.One.Contains("'Größe {0} der Ernte'"));
    }

    /// <summary>
    /// Such a chat was taken for one which is gone already, so it stayed in the workspace list for good.
    /// </summary>
    [TestCase(DAMAGED_JSON)]
    [TestCase(UNKNOWN_KIND_OF_MESSAGE)]
    public async Task AnUnreadableChatIsDeletedOnceTheUserAgrees(string json)
    {
        var chat = await StoreUnreadableChatAsync("Meeting notes", json);
        var dialog = new TestDataSourceDialog();
        dialog.Complete(DialogResult.Ok(true));

        var isGone = await WorkspaceBehaviour.DeleteChatAsync(dialog.Service, chat.WorkspaceId, chat.ChatId);

        var snapshot = await WorkspaceBehaviour.GetOrLoadWorkspaceTreeShellAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(isGone, Is.True);
            Assert.That(dialog.ShowCount, Is.EqualTo(1));
            Assert.That(QuestionOf(dialog), Does.Contain("'Meeting notes'").And.Contain("cannot open"), "The user has to know that nobody could look into this chat.");
            Assert.That(Directory.Exists(DirectoryOf(chat)), Is.False);
            Assert.That(snapshot.TemporaryChats, Is.Empty);
        }
    }

    [Test]
    public async Task AnUnreadableChatStaysWhenTheUserDeclines()
    {
        var chat = await StoreUnreadableChatAsync("Meeting notes", UNKNOWN_KIND_OF_MESSAGE);
        var dialog = new TestDataSourceDialog();
        dialog.Complete(DialogResult.Cancel());

        var isGone = await WorkspaceBehaviour.DeleteChatAsync(dialog.Service, chat.WorkspaceId, chat.ChatId);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isGone, Is.False, "The caller must not go on as if the chat were gone.");
            Assert.That(await File.ReadAllTextAsync(ThreadPathOf(chat)), Is.EqualTo(UNKNOWN_KIND_OF_MESSAGE));
        }
    }

    [Test]
    public async Task AReadableChatIsAskedAboutAsEver()
    {
        var chat = await StoreChatAsync("Meeting notes");
        var dialog = new TestDataSourceDialog();
        dialog.Complete(DialogResult.Ok(true));

        var isGone = await WorkspaceBehaviour.DeleteChatAsync(dialog.Service, chat.WorkspaceId, chat.ChatId);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isGone, Is.True);
            Assert.That(QuestionOf(dialog), Is.EqualTo("Are you sure you want to delete the temporary chat 'Meeting notes'?"));
            Assert.That(Directory.Exists(DirectoryOf(chat)), Is.False);
        }
    }

    [Test]
    public async Task NobodyIsAskedAboutAChatWhichIsNotThere()
    {
        var dialog = new TestDataSourceDialog();

        var isGone = await WorkspaceBehaviour.DeleteChatAsync(dialog.Service, Guid.Empty, Guid.NewGuid());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isGone, Is.True);
            Assert.That(dialog.ShowCount, Is.Zero);
        }
    }

    [Test]
    public void TheDirectoryTellsWhichChatItIs()
    {
        var temporaryChat = new LoadChat(Guid.Empty, Guid.NewGuid());
        var workspaceChat = new LoadChat(Guid.NewGuid(), Guid.NewGuid());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(WorkspaceBehaviour.GetChatOfDirectory(DirectoryOf(temporaryChat)), Is.EqualTo(temporaryChat));
            Assert.That(WorkspaceBehaviour.GetChatOfDirectory(DirectoryOf(workspaceChat)), Is.EqualTo(workspaceChat));
            Assert.That(WorkspaceBehaviour.GetChatOfDirectory(this.testDirectory), Is.Null);
        }
    }

    private static string? QuestionOf(TestDataSourceDialog dialog) => dialog.Parameters?.Get<string>(nameof(ConfirmDialog.Message));

    private static string DirectoryOf(LoadChat chat) => WorkspaceBehaviour.GetChatDirectory(chat.WorkspaceId, chat.ChatId);

    private static string ThreadPathOf(LoadChat chat) => Path.Join(DirectoryOf(chat), "thread.json");

    private static async Task<LoadChat> StoreChatAsync(string name)
    {
        var chat = new ChatThread { ChatId = Guid.NewGuid(), Name = name };
        Assert.That(await WorkspaceBehaviour.StoreChatAsync(chat), Is.True, "The chat could not be stored.");
        return new(chat.WorkspaceId, chat.ChatId);
    }

    private static async Task<LoadChat> StoreUnreadableChatAsync(string name, string json)
    {
        var chat = await StoreChatAsync(name);
        await File.WriteAllTextAsync(ThreadPathOf(chat), json);
        return chat;
    }
}