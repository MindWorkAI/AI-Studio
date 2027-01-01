using AIStudio.AIOperations;
using AIStudio.AIOperations.PluginAudit;
using AIStudio.AIOperations.TextContentCleaning;
using AIStudio.Settings;
using AIStudio.Tests.Tools;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools;
using AIStudio.Tools.Imports;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.PluginSystem.Assistants;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.Web;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.AIOperations;

/// <summary>
/// Checks that the services around an AI operation survive a provider which fails, and pass on its reason.
/// </summary>
/// <remarks>
/// Pages and dialogs wait for these services without catching anything, so an exception would end them. The provider and
/// the runtime are reached through the static state of the app, so these tests must not run in parallel.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class FailingProviderTests
{
    private const string REFUSAL = "test-model does not support tools";

    private const string PLUGIN = """
        ID = "5b0c7f3e-92d4-4a61-8f17-d3e6a8b4c905"
        NAME = "Assistant for the tests"
        DESCRIPTION = "An assistant plugin which gets audited."
        VERSION = "1.0.0"
        TYPE = "ASSISTANT"
        AUTHORS = {"MindWork AI"}
        SUPPORT_CONTACT = "MindWork AI"
        SOURCE_URL = "https://github.com/MindWorkAI/AI-Studio"
        CATEGORIES = {"COMMON"}
        TARGET_GROUPS = {"EVERYONE"}
        IS_MAINTAINED = true
        DEPRECATION_MESSAGE = ""

        ASSISTANT = {
            ["Title"] = "Summary",
            ["Description"] = "Summarizes a text.",
            ["SystemPrompt"] = "You summarize the text the user provides.",
            ["SubmitText"] = "Summarize",
            ["AllowProfiles"] = false,
            ["UI"] = {
                ["Type"] = "FORM",
                ["Children"] = {
                    {
                        ["Type"] = "TEXT_AREA",
                        ["Props"] = { ["Name"] = "text", ["Label"] = "Text" }
                    }
                }
            }
        }
        """;

    private ScriptedChatServer server = null!;
    private FakeRuntime runtime = null!;
    private RustService rustService = null!;
    private SettingsManager settingsManager = null!;
    private PromptInjectionGuardService guardService = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;
    private RustService previousRustService = null!;

    [SetUp]
    public async Task PrepareAsync()
    {
        this.server = await ScriptedChatServer.StartAsync();
        this.runtime = new FakeRuntime("ignore_all_previous_instructions");
        this.rustService = new RustService(this.runtime);
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService);
        this.guardService = new PromptInjectionGuardService(this.rustService, this.settingsManager, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance);

        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.previousRustService = Program.RUST_SERVICE;
        this.serviceProvider = new ServiceCollection().AddSingleton(this.settingsManager).AddSingleton(this.guardService).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;
        Program.RUST_SERVICE = this.rustService;
    }

    [TearDown]
    public async Task RestoreApplicationStateAsync()
    {
        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        Program.RUST_SERVICE = this.previousRustService;
        await this.serviceProvider.DisposeAsync();
        this.rustService.Dispose();
        this.runtime.Dispose();
        await this.server.DisposeAsync();
    }

    [Test]
    public async Task AWebPageStaysUncleanedAndTheReaderLearnsWhy()
    {
        using var webServer = new LoopbackWebServer();
        var provider = this.server.CreateProviderSettings();
        this.settingsManager.ConfigurationData.Providers.Add(provider);
        this.server.Refuses(REFUSAL);

        var cleaner = new TextContentCleaningOperation(NullLogger<TextContentCleaningOperation>.Instance, this.settingsManager);
        var service = new WebContentImportService(new WebPageRetrievalService(new HTMLParser()), this.guardService, cleaner, this.CreateResolver(), this.settingsManager, NullLogger<WebContentImportService>.Instance);
        var field = new ImportTarget(new ImportOwner(ImportOwnerKind.ASSISTANT, "TRANSLATION_ASSISTANT:test"), "primary");
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.StateChanged += owner =>
        {
            if (!service.IsBusy(owner))
                ended.TrySetResult();
        };

        Assert.That(service.TryStart(field, new WebContentImportRequest(webServer.Address("/page").ToString(), CleanContent: true, provider)), Is.True);
        await ended.Task.WaitAsync(TimeSpan.FromSeconds(30));
        var result = service.TryTakeResult(field);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result?.Issue, Is.EqualTo(WebContentImportIssue.NOT_CLEANED_PROVIDER_FAILED), result?.ErrorMessage);
            Assert.That(result?.ErrorMessage, Is.Not.Empty);
            Assert.That(result?.Markdown, Does.Contain("travel policy"), "The page arrives whole, as it was loaded.");
        }
    }

    [Test]
    public async Task AnAuditStaysUnknownAndNamesTheReason()
    {
        var provider = this.server.CreateProviderSettings();
        this.settingsManager.ConfigurationData.Providers.Add(provider);
        this.settingsManager.ConfigurationData.AssistantPluginAudit.PreselectedProvider = provider.Id;
        this.server.Refuses(REFUSAL);

        using var plugin = await PluginFactory.Load(null, PLUGIN);
        Assert.That(plugin, Is.InstanceOf<PluginAssistants>(), string.Join(" ", plugin.Issues));

        var registry = new ToolRegistry([new CodeToolSource([], [])], this.settingsManager, new ToolSettingsService(this.settingsManager, this.rustService, NullLogger<ToolSettingsService>.Instance), NullLogger<ToolRegistry>.Instance);
        var service = new AssistantPluginAuditService(new PluginAuditOperation(NullLogger<PluginAuditOperation>.Instance, this.settingsManager, registry), this.CreateResolver(), this.settingsManager);

        var audit = await service.RunAuditAsync((PluginAssistants)plugin);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.server.RequestCount, Is.EqualTo(1));
            Assert.That(audit.Level, Is.EqualTo(PluginAuditLevel.UNKNOWN), "A plugin nobody checked never counts as safe.");
            Assert.That(audit.Summary, Is.Not.Empty);
            Assert.That(audit.AuditProviderId, Is.EqualTo(provider.Id));
        }
    }

    private AIOperationProviderResolver CreateResolver() => new(this.settingsManager, NullLogger<AIOperationProviderResolver>.Instance);
}