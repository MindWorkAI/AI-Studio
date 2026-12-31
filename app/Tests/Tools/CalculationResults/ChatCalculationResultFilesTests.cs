using AIStudio.Chat;
using AIStudio.Settings;
using AIStudio.Tools;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.CalculationResults;

/// <summary>
/// Checks that the files of calculation results follow their chat when it is stored, moved, copied, or deleted.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class ChatCalculationResultFilesTests
{
    private string? previousDataDirectory;

    private string dataDirectory = null!;

    [SetUp]
    public async Task PrepareDataDirectory()
    {
        // The data directory is static state of the whole application, see WorkspaceChatStoreTests:
        this.previousDataDirectory = SettingsManager.DataDirectory;
        this.dataDirectory = Directory.CreateTempSubdirectory("chat-calculation-results-").FullName;
        SettingsManager.DataDirectory = this.dataDirectory;
        WorkspaceBehaviour.TestDataDirectory = this.dataDirectory;
        TemporaryFiles.Initialize(this.dataDirectory, NullLogger.Instance);
        await WorkspaceBehaviour.ForceReloadWorkspaceTreeAsync();
    }

    [TearDown]
    public void RemoveDataDirectory()
    {
        SettingsManager.DataDirectory = this.previousDataDirectory;
        WorkspaceBehaviour.TestDataDirectory = null;
        WorkspaceBehaviour.InvalidateWorkspaceTreeCache();
        TemporaryFiles.Initialize(TestHost.DATA_DIRECTORY, NullLogger.Instance);
        Directory.Delete(this.dataDirectory, true);
    }

    [Test]
    public async Task StoringAChatTakesItsResultsIntoItsFolder()
    {
        var chat = await CreateChatWithAnswersAsync(1);

        await StoreAsync(chat);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(FilesOf(chat), Is.EqualTo(new[] { "r1.json" }));
            Assert.That(this.StagedFilesOf(chat), Is.Empty);
            Assert.That(await CanBeReadAsync(chat, "r1"), Is.True);
        }
    }

    /// <summary>
    /// A chat may be stored while one of its answers is still being written.
    /// </summary>
    [Test]
    public async Task AResultWhoseReferenceIsStillMissingStaysWhereItIs()
    {
        var chat = await CreateChatWithAnswersAsync(1);
        var running = await StoreResultAsync(chat);

        await StoreAsync(chat);
        AddAnswer(chat, running);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(FilesOf(chat), Is.EqualTo(new[] { "r1.json" }));
            Assert.That(await CanBeReadAsync(chat, "r1"), Is.True);
            Assert.That(await CanBeReadAsync(chat, "r2"), Is.True);
        }
    }

    [Test]
    public async Task TheResultsOfADeletedAnswerGoWhenTheChatIsStored()
    {
        var chat = await CreateChatWithAnswersAsync(2);
        await StoreAsync(chat);

        chat.Remove(chat.Blocks[0].Content!);
        var filesBefore = FilesOf(chat);
        await StoreAsync(chat);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(filesBefore, Is.EqualTo(new[] { "r1.json", "r2.json" }), "The chat on the disk still refers to the result.");
            Assert.That(FilesOf(chat), Is.EqualTo(new[] { "r2.json" }));
            Assert.That((await StoreResultAsync(chat)).Id, Is.EqualTo("r3"));
        }
    }

    [Test]
    public async Task OnlyFilesOfResultsAreDeleted()
    {
        var chat = await CreateChatWithAnswersAsync(1);
        await StoreAsync(chat);
        await File.WriteAllTextAsync(Path.Join(FolderOf(chat), "notes.txt"), "Mine");

        chat.Remove(chat.Blocks[0].Content!);
        await StoreAsync(chat);

        Assert.That(FilesOf(chat), Is.EqualTo(new[] { "notes.txt" }));
    }

    [Test]
    public async Task TheFolderGoesWithTheLastResult()
    {
        var chat = await CreateChatWithAnswersAsync(1);
        await StoreAsync(chat);

        chat.Remove(chat.Blocks[0].Content!);
        await StoreAsync(chat);

        Assert.That(Directory.Exists(FolderOf(chat)), Is.False);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task TheResultsMoveAlongWithTheChat(bool storeUnsavedChanges)
    {
        var workspace = (await WorkspaceBehaviour.TryCreateWorkspaceAsync("Projects")).Workspace.WorkspaceId;
        var chat = await CreateChatWithAnswersAsync(1);
        await StoreAsync(chat);
        AddAnswer(chat, await StoreResultAsync(chat));

        await WorkspaceBehaviour.MoveChatAsync(chat, workspace, storeUnsavedChanges);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chat.WorkspaceId, Is.EqualTo(workspace));
            Assert.That(FilesOf(chat), Is.EqualTo(storeUnsavedChanges ? new[] { "r1.json", "r2.json" } : ["r1.json"]));
            Assert.That(await CanBeReadAsync(chat, "r1"), Is.True);
            Assert.That(await CanBeReadAsync(chat, "r2"), Is.True, "The answer the user did not save yet keeps its result as well.");
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ACopyGetsResultsOfItsOwnUnderTheSameIds(bool isStored)
    {
        var chat = await CreateChatWithAnswersAsync(2);
        if (isStored)
            await StoreAsync(chat);

        var copy = await WorkspaceBehaviour.CopyChatAsync(chat, "Copy");
        copy.RuntimeComponent = AIStudio.Tools.Components.CHAT;
        await WorkspaceBehaviour.DeleteChatWithoutAskingAsync(chat.WorkspaceId, chat.ChatId);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(FilesOf(copy), Is.EqualTo(new[] { "r1.json", "r2.json" }));
            Assert.That(await CanBeReadAsync(copy, "r1"), Is.True);
            Assert.That(await CanBeReadAsync(copy, "r2"), Is.True);
            Assert.That((await StoreResultAsync(copy)).Id, Is.EqualTo("r3"), "The messages of the copy name r1 and r2.");
        }
    }

    [Test]
    public async Task ACopyWithoutAnAnswerDoesNotGetItsResult()
    {
        var chat = await CreateChatWithAnswersAsync(2);
        await StoreAsync(chat);

        var copy = await WorkspaceBehaviour.CopyChatAsync(chat, "Copy", continuation => continuation.Blocks.RemoveAt(0));

        Assert.That(FilesOf(copy), Is.EqualTo(new[] { "r2.json" }));
    }

    [Test]
    public async Task AMissingFileDoesNotKeepAChatFromBeingCopied()
    {
        var chat = await CreateChatWithAnswersAsync(2);
        await StoreAsync(chat);
        File.Delete(Path.Join(FolderOf(chat), "r1.json"));

        var copy = await WorkspaceBehaviour.CopyChatAsync(chat, "Copy");

        Assert.That(FilesOf(copy), Is.EqualTo(new[] { "r2.json" }));
    }

    [Test]
    public async Task ADeletedChatLeavesNoResultBehind()
    {
        var chat = await CreateChatWithAnswersAsync(1);
        await StoreAsync(chat);
        AddAnswer(chat, await StoreResultAsync(chat));

        await WorkspaceBehaviour.DeleteChatWithoutAskingAsync(chat.WorkspaceId, chat.ChatId);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Directory.Exists(FolderOf(chat)), Is.False);
            Assert.That(this.StagedFilesOf(chat), Is.Empty);
        }
    }

    /// <summary>
    /// Organizations update late and sometimes go back, so a chat may hold a kind of result which only a newer version knows.
    /// </summary>
    [Test]
    public async Task AChatWithAResultOfAnUnknownKindIsLoadedAndKeepsIt()
    {
        var chat = await CreateChatWithAnswersAsync(2);
        await StoreAsync(chat);
        var writtenByNewerVersion = ReplaceFirst(await ReadThreadAsync(chat), "\"kind\": \"VECTOR\"", "\"kind\": \"HOLOGRAM\"");
        await File.WriteAllTextAsync(ThreadPathOf(chat), writtenByNewerVersion);

        var loaded = await WorkspaceBehaviour.LoadChatAsync(new(chat.WorkspaceId, chat.ChatId));
        Assert.That(loaded, Is.Not.Null, "One result must not cost the whole chat.");
        loaded!.RuntimeComponent = AIStudio.Tools.Components.CHAT;
        await StoreAsync(loaded);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await ReadThreadAsync(chat), Does.Contain("\"kind\": \"HOLOGRAM\""), "The newer version has to know the result again.");
            Assert.That(FilesOf(chat), Is.EqualTo(new[] { "r1.json", "r2.json" }));
            Assert.That(await CanBeReadAsync(loaded, "r2"), Is.True);
        }
    }

    private static async Task<ChatThread> CreateChatWithAnswersAsync(int answerCount)
    {
        var chat = new ChatThread { ChatId = Guid.NewGuid(), Name = "Vectors", RuntimeComponent = AIStudio.Tools.Components.CHAT };
        for (var index = 0; index < answerCount; index++)
            AddAnswer(chat, await StoreResultAsync(chat));

        return chat;
    }

    private static void AddAnswer(ChatThread chat, StoredCalculationResult result) => chat.Blocks.Add(new()
    {
        ContentType = ContentType.TEXT,
        Role = ChatRole.AI,
        Time = DateTimeOffset.UnixEpoch.AddMinutes(chat.Blocks.Count),
        Content = new ContentText { Text = $"The result is {result.Id}.", StoredResults = [result] },
    });

    private static async Task StoreAsync(ChatThread chat) => Assert.That(await WorkspaceBehaviour.StoreChatAsync(chat), Is.True, "The chat could not be stored.");

    private static CalculationResultStore StoreOf(ChatThread chat) => new(ChatCalculationResults.For(chat)!, NullLogger.Instance);

    private static async Task<StoredCalculationResult> StoreResultAsync(ChatThread chat) => (await StoreOf(chat).StoreAsync(
        new("call-1", "linear_algebra", "scale_vector", "result", CalculationResultKind.VECTOR, 1, 1, null, null, SymbolicVerification.PROVED, [new() { Exact = ["1/3"] }]),
        CancellationToken.None)).Result!;

    private static async Task<bool> CanBeReadAsync(ChatThread chat, string id)
    {
        var store = StoreOf(chat);
        await using var reader = await store.OpenAsync(store.FindResults().Single(result => result.Id == id), CancellationToken.None);
        return reader.Header.Id == id && await reader.ReadRowsAsync().CountAsync() is 1;
    }

    private static string ThreadPathOf(ChatThread chat) => Path.Join(WorkspaceBehaviour.GetChatDirectory(chat.WorkspaceId, chat.ChatId), "thread.json");

    private static Task<string> ReadThreadAsync(ChatThread chat) => File.ReadAllTextAsync(ThreadPathOf(chat));

    private static string ReplaceFirst(string text, string original, string replacement)
    {
        var index = text.IndexOf(original, StringComparison.Ordinal);
        Assert.That(index, Is.Not.Negative, $"The text does not hold '{original}'.");
        return $"{text[..index]}{replacement}{text[(index + original.Length)..]}";
    }

    private static string FolderOf(ChatThread chat) => Path.Join(WorkspaceBehaviour.GetChatDirectory(chat.WorkspaceId, chat.ChatId), "dataResults");

    private static string[] FilesOf(ChatThread chat) => FileNamesIn(FolderOf(chat));

    private string[] StagedFilesOf(ChatThread chat) => FileNamesIn(Path.Join(this.dataDirectory, "tmp", "calculation-results", chat.ChatId.ToString()));

    private static string[] FileNamesIn(string directory) => Directory.Exists(directory)
        ? Directory.GetFiles(directory).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal).ToArray()
        : [];
}