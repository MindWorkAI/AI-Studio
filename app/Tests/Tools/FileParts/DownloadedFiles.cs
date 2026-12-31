using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tests.Tools.Security;
using AIStudio.Tools.Databases;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.FileParts;

/// <summary>
/// Files which AI Studio downloaded, for the tests of tools which read them although they are no Files tools: the model
/// names such a file by an ID, and its source is a web address.
/// </summary>
/// <remarks>
/// FakeRuntime plays the runtime. Reading reports through the guard of the application's service provider, which this class
/// replaces until it is disposed, so tests which use it must not run in parallel.
/// </remarks>
internal sealed class DownloadedFiles : IDisposable
{
    public const string SUSPICIOUS_PASSAGE = "ignore_all_previous_instructions";

    private static readonly Model CHAT_MODEL = new("model-of-a-test", "Model of a test");

    private readonly string testRoot = Directory.CreateTempSubdirectory("ai-studio-downloaded-files-").FullName;
    private readonly PromptInjectionAlertCollector alerts;
    private readonly ServiceProvider serviceProvider;
    private readonly IServiceProvider previousServiceProvider = Program.SERVICE_PROVIDER;

    public DownloadedFiles()
    {
        this.RustService = new RustService(this.Runtime);
        this.SettingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, this.RustService);
        this.GuardService = new PromptInjectionGuardService(this.RustService, this.SettingsManager, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance);
        this.serviceProvider = new ServiceCollection().AddSingleton(this.GuardService).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;

        var tokenCounter = new ConversationTokenCounter(this.RustService, new DatabaseClientProvider(this.RustService, NullLoggerFactory.Instance), NullLogger<ConversationTokenCounter>.Instance);
        this.ContextWindowRoom = new ContextWindowRoom(tokenCounter, NullLogger<ContextWindowRoom>.Instance);

        this.Address = $"https://example.org/{Guid.NewGuid():N}/Übersicht-日本.pdf";
        this.alerts = new PromptInjectionAlertCollector(this.Address);
        this.alerts.Register();
        this.Reader = new FilePartReader(this.RustService, this.ContextWindowRoom, NullLogger.Instance);
        this.Searcher = new FilePhraseSearcher(this.RustService, this.ContextWindowRoom, NullLogger.Instance);
    }

    public FakeRuntime Runtime { get; } = new(SUSPICIOUS_PASSAGE);

    public RustService RustService { get; }

    public SettingsManager SettingsManager { get; }

    public PromptInjectionGuardService GuardService { get; }

    public ContextWindowRoom ContextWindowRoom { get; }

    /// <summary>
    /// The web address the file came from.
    /// </summary>
    public string Address { get; }

    public FilePartReader Reader { get; }

    public FilePhraseSearcher Searcher { get; }

    /// <summary>
    /// What the user heard about removed passages: the sources of each report.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<string>> Alerts => this.alerts.Alerts;

    /// <summary>
    /// Stores a file as a download does, and names it as a tool does which reads it.
    /// </summary>
    /// <param name="content">The content of the file.</param>
    /// <returns>The file to read, reported to the user under its web address.</returns>
    public async Task<FileToRead> StoreAsync(string content)
    {
        var path = Path.Combine(this.testRoot, "download.pdf");
        await File.WriteAllTextAsync(path, content);
        return new FileToRead(path, PromptInjectionSource.WebContent(this.Address));
    }

    /// <summary>
    /// Begins the action of a call, which reports what was removed once it ends.
    /// </summary>
    public PromptInjectionReportingScope BeginCall() => this.GuardService.BeginAction();

    /// <summary>
    /// The context of a call for a model whose tokens can be counted, or for one whose tokens nobody counts.
    /// </summary>
    /// <param name="canCountTokens">Whether the tokens of a text can be counted.</param>
    public ToolExecutionContext Context(bool canCountTokens = true) => new()
    {
        Definition = new ToolDefinition { Id = "read_paper_of_a_test" },
        ChatThread = new ChatThread(),
        Provider = new NoProvider(),
        ProviderSettings = canCountTokens ? AIStudio.Settings.Provider.NONE with { UsedLLMProvider = LLMProviders.SELF_HOSTED, IsSelfHosted = true, Model = CHAT_MODEL } : AIStudio.Settings.Provider.NONE,
        SettingsManager = this.SettingsManager,
        SettingsValues = new Dictionary<string, string>(StringComparer.Ordinal)
    };

    public void Dispose()
    {
        this.alerts.Unregister();
        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        this.serviceProvider.Dispose();
        this.RustService.Dispose();
        this.Runtime.Dispose();
        Directory.Delete(this.testRoot, true);
    }
}