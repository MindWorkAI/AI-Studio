using System.Runtime.CompilerServices;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Rust;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Checks a whole answer in which the AI replaces a file of the user: it reads the file first, or nothing happens.
/// </summary>
/// <remarks>
/// The model asks for several calls at once, or for one after another. Only in the latter case did it see the content of
/// the file before it wrote the new one. The user is played by the streaming event of the answer.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ReplacedFileLoopTests : ToolRegistryTestBase
{
    private const string READ = ToolSelectionRules.READ_FILE_TOOL_ID;
    private const string WRITE = ToolSelectionRules.WRITE_FILE_TOOL_ID;

    private string testRoot = string.Empty;
    private string path = string.Empty;

    [SetUp]
    public void CreateFile()
    {
        this.testRoot = Directory.CreateTempSubdirectory("ai-studio-replaced-files-").FullName;
        this.path = Path.Combine(this.testRoot, "Ablage", "Notiz.md");
        Directory.CreateDirectory(Path.GetDirectoryName(this.path)!);
        File.WriteAllText(this.path, "Vom Nutzer geändert.");
        this.SettingsManager.ConfigurationData.Tools.Settings[FilesToolSettingsFields.OWNER_ID] = new(StringComparer.Ordinal)
        {
            [FileWritingSettings.WRITE_FOLDER_SETTING] = Path.GetDirectoryName(this.path)!,
        };
    }

    [TearDown]
    public void DeleteTestRoot() => Directory.Delete(this.testRoot, true);

    [Test]
    public async Task AFileReadInTheRoundBeforeIsReplacedOnceTheUserAgreed()
    {
        var run = await this.RunAsync(isAllowedForChat: false, [READ], [WRITE]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await File.ReadAllTextAsync(this.path), Is.EqualTo("Neu."));
            Assert.That(run.QuestionsAbout, Is.EqualTo(new[] { READ, WRITE }));
            Assert.That(run.Results[1], Does.Contain("overwritten"));
        }
    }

    [Test]
    public async Task AnUnreadFileStaysAsItIsAndNobodyIsAsked()
    {
        var run = await this.RunAsync(isAllowedForChat: false, [WRITE]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await File.ReadAllTextAsync(this.path), Is.EqualTo("Vom Nutzer geändert."));
            Assert.That(run.QuestionsAbout, Is.Empty, "Nobody has to decide about a call which never runs.");
            Assert.That(run.Results.Single(), Does.Contain(FileWritingErrorCodes.NOT_READ));
        }
    }

    [Test]
    public async Task ReadingAndReplacingInTheSameRoundTakesASecondAttempt()
    {
        var run = await this.RunAsync(isAllowedForChat: false, [READ, WRITE], [WRITE]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Results[1], Does.Contain(FileWritingErrorCodes.NOT_READ), "The model wrote the new content before it saw the old one.");
            Assert.That(run.Results[2], Does.Contain("overwritten"));
            Assert.That(run.QuestionsAbout, Is.EqualTo(new[] { READ, WRITE }));
            Assert.That(await File.ReadAllTextAsync(this.path), Is.EqualTo("Neu."));
        }
    }

    [Test]
    public async Task AToolAllowedForTheChatStillAsksBeforeItReplacesAFile()
    {
        var run = await this.RunAsync(isAllowedForChat: true, [WRITE], [READ], [WRITE], [WRITE]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.QuestionsAbout, Is.EqualTo(new[] { WRITE, WRITE }), "Reading was allowed for the chat, but replacing a file asks every time.");
            Assert.That(run.Results[0], Does.Contain(FileWritingErrorCodes.NOT_READ), "The allowance must not let the call run either.");
            Assert.That(run.Results[3], Does.Contain("overwritten"), "The AI knows what it wrote a round before.");
        }
    }

    /// <summary>
    /// Runs the loop with a model which makes the given calls, and a user who agrees to every one.
    /// </summary>
    /// <param name="isAllowedForChat">Whether the user allowed both tools for the chat beforehand.</param>
    /// <param name="rounds">The tools which the model calls, round by round.</param>
    private async Task<Run> RunAsync(bool isAllowedForChat, params string[][] rounds)
    {
        var thread = new ChatThread { RuntimeAsksForToolApproval = true };
        if (isAllowedForChat)
            thread.ApprovedToolCollectionIds.UnionWith([READ, WRITE]);

        var writeFile = new WriteFileTool(this.CreateToolSettingsService(), new DefaultWriteFolder(null, LinuxPackageType.NOT_APPLICABLE), NullLogger<WriteFileTool>.Instance);
        var questionsAbout = new List<string>();
        var answer = new ContentText();
        answer.StreamingEvent = () =>
        {
            if (answer.PendingToolApproval is { IsAnswered: false } request)
            {
                questionsAbout.Add(request.ToolName == writeFile.GetDisplayName() ? WRITE : request.ToolName);
                request.Answer(ToolApprovalDecision.RUN);
            }

            return Task.CompletedTask;
        };

        var readFile = new TestTool(Definition(READ), execute: _ => new ToolExecutionResult
        {
            TextContent = File.ReadAllText(this.path),
            KnownFileContents = [new KnownFileContent(FileState.Read(this.path)!, [KnownFilePart.WHOLE_FILE])],
        });

        var adapter = new ScriptedAdapter(rounds);
        var context = new ToolCallingLoopContext
        {
            ChatThread = thread,
            Offer = OfferOf(readFile, writeFile),
            ToolExecutor = this.CreateToolExecutor(),
            Provider = new NoProvider(),
            CurrentAssistantContent = answer,
            ProviderInstanceName = "Test provider",
            ProviderType = LLMProviders.NONE,
            ModelId = "test-model",
            ToolApproval = ToolApprovalPolicy.DEFAULT with { MayApproveForWholeChat = true },
        };

        await foreach (var _ in new ToolCallingLoop(NullLogger<ToolCallingLoop>.Instance).RunAsync(adapter, context))
        {
        }

        return new Run(questionsAbout, adapter.RecordedResults);
    }

    private sealed record Run(IReadOnlyList<string> QuestionsAbout, IReadOnlyList<string> Results);

    /// <summary>
    /// A model which makes the calls it is told, and then answers.
    /// </summary>
    private sealed class ScriptedAdapter(string[][] rounds) : IToolCallingProviderAdapter
    {
        private int round;

        /// <summary>
        /// The results of the calls, in their order.
        /// </summary>
        public List<string> RecordedResults { get; } = [];

        /// <inheritdoc />
        public IReadOnlyList<string> RecordedRequestTexts => [];

        /// <inheritdoc />
        public async IAsyncEnumerable<ToolCallingStreamEvent> ExecuteRoundAsync(string? finalResponseInstruction, bool mayCallTools, [EnumeratorCancellation] CancellationToken token = default)
        {
            await Task.Yield();
            var toolIds = this.round < rounds.Length ? rounds[this.round] : [];
            var roundNumber = this.round++;
            IReadOnlyList<ToolCallingRequestedCall> calls = [..toolIds.Select((toolId, index) => new ToolCallingRequestedCall($"call-{roundNumber}-{index}", toolId, toolId is WRITE ? """{"path":"Ablage/Notiz.md","content":"Neu.","if_exists":"overwrite"}""" : "{}", true))];
            yield return ToolCallingStreamEvent.RoundCompleted(new ToolCallingRound(calls.Count is 0 ? "Here is the answer." : string.Empty, calls, []));
        }

        /// <inheritdoc />
        public void RecordAssistantTurn()
        {
        }

        /// <inheritdoc />
        public void RecordToolResult(string callId, string content, bool isError = false) => this.RecordedResults.Add(content);

        public void RecordLoadedTools(string callId, string content, IReadOnlyList<RunnableTool> loadedTools) => this.RecordedResults.Add(content);
    }
}