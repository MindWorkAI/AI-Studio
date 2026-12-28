using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Chat.Charts;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Chat.Charts;
using AIStudio.Tools;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Charts;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks that a chat which a newer version of AI Studio stored still opens, and that storing it again keeps what
/// only the newer version understands.
/// </summary>
/// <remarks>
/// Organizations update late and sometimes go back, and a backup may come from a computer with a newer version.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ChatFromNewerVersionTests
{
    private string? previousDataDirectory;

    private string dataDirectory = null!;

    [SetUp]
    public async Task PrepareDataDirectory()
    {
        // The data directory is static state of the whole application, see WorkspaceChatStoreTests:
        this.previousDataDirectory = SettingsManager.DataDirectory;
        this.dataDirectory = Directory.CreateTempSubdirectory("chat-from-newer-version-").FullName;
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

    /// <summary>
    /// The newer version needs everything of the chart back: its type is worth nothing without the data which came along.
    /// </summary>
    [Test]
    public async Task AChatWithAChartOfAnUnknownTypeIsLoadedAndKeepsTheChart()
    {
        var chat = await StoreChatAsync(TestChart.Answer());
        await ReplaceInThreadAsync(chat, "\"type\": \"BAR\"", "\"type\": \"BOXPLOT\", \"whisker_rule\": { \"Name\": \"tukey\", \"factor\": 1.5 }");
        await ReplaceInThreadAsync(chat, "\"id\": \"c1\"", "\"id\": \"c1\", \"drawnBy\": \"engine-2\"");
        await ReplaceInThreadAsync(chat, "\"name\": \"Product A\"", "\"name\": \"Product A\", \"quartiles\": [ 1, 2.5, 4 ]");
        var writtenByNewerVersion = await ReadThreadAsync(chat);

        var loaded = await LoadAsync(chat);
        Assert.That(loaded, Is.Not.Null, "One chart must not cost the whole chat.");
        var answer = AnswerOf(loaded!);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Charts, Has.Count.EqualTo(1));
            Assert.That(answer.Charts[0].Spec.Type, Is.Null);
            Assert.That(answer.FindChart("c1"), Is.Null, "The title and the table have to stand for the chart.");
        }

        await StoreAsync(loaded!);
        AssertHoldsTheSameChart(await ReadThreadAsync(chat), writtenByNewerVersion);

        // Many places work with a copy of the chat, such as an answer which is still being written:
        AnswerOf(loaded!).Charts = AnswerOf(loaded!).DeepClone() is ContentText copy ? copy.Charts : [];
        await StoreAsync(loaded!);
        AssertHoldsTheSameChart(await ReadThreadAsync(chat), writtenByNewerVersion);
    }

    [Test]
    public async Task AChartWithAnUnknownAxisIsNotShownAndKept()
    {
        var chat = await StoreChatAsync(TestChart.Answer());
        await ReplaceInThreadAsync(chat, "\"x_axis\": \"CATEGORY\"", "\"x_axis\": \"LOGARITHMIC\"");

        var loaded = await LoadAsync(chat);
        Assert.That(loaded, Is.Not.Null);
        Assert.That(AnswerOf(loaded!).FindChart("c1"), Is.Null, "The axis would show something else than the chart means.");

        await StoreAsync(loaded!);
        Assert.That(await ReadThreadAsync(chat), Does.Contain("\"x_axis\": \"LOGARITHMIC\""));
    }

    [Test]
    public async Task AChartWithOnlyAdditionalDataIsShownAndKeepsIt()
    {
        var chat = await StoreChatAsync(TestChart.Answer());
        await ReplaceInThreadAsync(chat, "\"type\": \"BAR\"", "\"type\": \"BAR\", \"footnote\": \"Größe\"");

        var loaded = await LoadAsync(chat);
        Assert.That(loaded, Is.Not.Null);
        Assert.That(AnswerOf(loaded!).FindChart("c1"), Is.Not.Null);

        await StoreAsync(loaded!);
        Assert.That(ReadChart(await ReadThreadAsync(chat))["spec"]!["footnote"]!.GetValue<string>(), Is.EqualTo("Größe"));
    }

    /// <summary>
    /// The arguments of the tool name every type and axis, so a value for the unknown ones must not appear there.
    /// </summary>
    [Test]
    public void TheModelIsOfferedOnlyTypesWhichCanBeShown()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var type in RenderChartArguments.TYPES)
            foreach (var axis in RenderChartArguments.AXES)
                Assert.That(new ChatChartSpec { TypeName = type, XAxisName = axis }.IsKnown, Is.True, $"{type} with {axis}");
        }
    }

    [Test]
    public async Task AMessageWithAnUnknownPresentationShowsItsTextAndKeepsThePresentation()
    {
        var chat = await StoreChatAsync(new()
        {
            Text = "The text stays canonical.",
            Presentation = new() { KnownKind = ContentPresentationKind.SWOT_ANALYSIS, Data = JsonElement.Parse("""{ "heading": "Größe" }""") },
        });
        await ReplaceInThreadAsync(chat, "\"kind\": \"SWOT_ANALYSIS\"", "\"kind\": \"TIMELINE\"");
        var writtenByNewerVersion = ReadContent(await ReadThreadAsync(chat))["presentation"];

        var loaded = await LoadAsync(chat);
        Assert.That(loaded, Is.Not.Null, "One presentation must not cost the whole chat.");
        var answer = AnswerOf(loaded!);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Text, Is.EqualTo("The text stays canonical."));
            Assert.That(answer.Presentation!.KnownKind, Is.EqualTo(ContentPresentationKind.NONE), "No view shows it, so the text does.");
        }

        answer.Presentation = answer.Presentation!.DeepClone();
        await StoreAsync(loaded!);
        Assert.That(JsonNode.DeepEquals(ReadContent(await ReadThreadAsync(chat))["presentation"], writtenByNewerVersion), Is.True, "The newer version has to find its view again.");
    }

    [Test]
    public async Task AChatWithUnknownValuesIsLoadedFoundAndStoredAgain()
    {
        var chat = await StoreChatAsync(new() { Text = "The harvest was good." });
        await ReplaceInThreadAsync(chat, "\"role\": \"AI\"", "\"role\": \"MODERATOR\"");
        await ReplaceInThreadAsync(chat, "\"data_security\": \"NOT_SPECIFIED\"", "\"data_security\": { \"region\": \"EU\" }");
        await WorkspaceBehaviour.ForceReloadWorkspaceTreeAsync();

        var found = await WorkspaceBehaviour.SearchWorkspaceChatsAsync("harvest", true);
        var loaded = await LoadAsync(chat);
        Assert.That(loaded, Is.Not.Null, "One value must not cost the whole chat.");
        await StoreAsync(loaded!);
        var loadedAgain = await LoadAsync(chat);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found.TemporaryChats.Select(result => result.Chat.ChatId), Is.EqualTo(new[] { chat.ChatId }));
            Assert.That(AnswerOf(loaded!).Text, Is.EqualTo("The harvest was good."));
            Assert.That(loaded!.Blocks.Single().Role, Is.EqualTo(ChatRole.UNKNOWN));
            Assert.That(loaded.DataSecurity, Is.EqualTo(DataSourceSecurity.SELF_HOSTED), "What this version does not know counts as the strictest value.");
            Assert.That(loadedAgain!.DataSecurity, Is.EqualTo(DataSourceSecurity.SELF_HOSTED));
        }
    }

    /// <summary>
    /// Without the message, storing the chat would delete it for good. The newer version still opens the chat.
    /// </summary>
    [Test]
    public async Task AChatWithAnUnknownKindOfMessageIsNotLoadedAndStaysAsItIs()
    {
        var chat = await StoreChatAsync(new() { Text = "The harvest was good." });
        await ReplaceInThreadAsync(chat, "\"$type\": \"text\"", "\"$type\": \"video\"");
        var writtenByNewerVersion = await ReadThreadAsync(chat);

        var loaded = await LoadAsync(chat);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(loaded, Is.Null);
            Assert.That(await ReadThreadAsync(chat), Is.EqualTo(writtenByNewerVersion));
        }
    }

    private static ContentText AnswerOf(ChatThread chat) => (ContentText)chat.Blocks.Single().Content!;

    private static JsonNode ReadContent(string thread) => JsonNode.Parse(thread)!["blocks"]![0]!["content"]!;

    private static JsonNode ReadChart(string thread) => ReadContent(thread)["charts"]![0]!;

    private static void AssertHoldsTheSameChart(string thread, string expectedThread)
    {
        var chart = ReadChart(thread);
        var expectedChart = ReadChart(expectedThread);
        Assert.That(JsonNode.DeepEquals(chart, expectedChart), Is.True, $"The chart is {chart.ToJsonString()} instead of {expectedChart.ToJsonString()}.");
    }

    private static async Task<ChatThread> StoreChatAsync(ContentText answer)
    {
        var chat = new ChatThread
        {
            ChatId = Guid.NewGuid(),
            Name = "From a newer version",
            Blocks =
            [
                new()
                {
                    ContentType = ContentType.TEXT,
                    Role = ChatRole.AI,
                    Time = DateTimeOffset.UnixEpoch,
                    Content = answer,
                },
            ],
        };

        await StoreAsync(chat);
        return chat;
    }

    private static async Task StoreAsync(ChatThread chat) => Assert.That(await WorkspaceBehaviour.StoreChatAsync(chat), Is.True, "The chat could not be stored.");

    private static Task<ChatThread?> LoadAsync(ChatThread chat) => WorkspaceBehaviour.LoadChatAsync(new(chat.WorkspaceId, chat.ChatId));

    private static string ThreadPathOf(ChatThread chat) => Path.Join(WorkspaceBehaviour.GetChatDirectory(chat.WorkspaceId, chat.ChatId), "thread.json");

    private static Task<string> ReadThreadAsync(ChatThread chat) => File.ReadAllTextAsync(ThreadPathOf(chat));

    private static async Task ReplaceInThreadAsync(ChatThread chat, string original, string replacement)
    {
        var text = await ReadThreadAsync(chat);
        Assert.That(text, Does.Contain(original), "The chat does not hold what the test wants to change.");
        await File.WriteAllTextAsync(ThreadPathOf(chat), text.Replace(original, replacement, StringComparison.Ordinal));
    }
}