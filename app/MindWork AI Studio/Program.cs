using AIStudio.Agents.Harnesses;
using AIStudio.Agents.Harnesses.BusinessTeam;
using AIStudio.Agents.Sessions;
using AIStudio.AIOperations;
using AIStudio.AIOperations.ConversationSummary;
using AIStudio.AIOperations.DataSourceChoice;
using AIStudio.AIOperations.DocumentStructureAnalysis;
using AIStudio.AIOperations.DocumentTemplateFilling;
using AIStudio.AIOperations.ImageDescription;
using AIStudio.AIOperations.ImageQuestion;
using AIStudio.AIOperations.MailTrust;
using AIStudio.AIOperations.PluginAudit;
using AIStudio.AIOperations.RetrievalContextValidation;
using AIStudio.AIOperations.TextContentCleaning;
using AIStudio.Assistants;
using AIStudio.Assistants.BeyondFactsLab;
using AIStudio.Assistants.ModelComparison;
using AIStudio.Assistants.VisualBriefing;
using AIStudio.Chat;
using AIStudio.Chat.Compression;
using AIStudio.Chat.Embedded;
using AIStudio.Settings;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.Databases;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.AIJobs;
using AIStudio.Tools.AssistantLaunch;
using AIStudio.Tools.AssistantSessions;
using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.ImageDescriptions;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Mail.Trust;
using AIStudio.Tools.Media;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.PluginSystem.Assistants;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.MailboxChanges;
using AIStudio.Tools.ToolCallingSystem.Harness;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.AgentMode;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.CalculationResults;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Charts;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature.Arxiv;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.SemanticSearch;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.WebSearch;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.WebSearch.SearXNG;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.WebSearch.Staan;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.WebSearch.Tavily;
using AIStudio.Tools.ToolCallingSystem.ToolSearch;
using AIStudio.Tools.Web;

using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Logging.Console;

using MudBlazor.Services;

using MudExtensions.Services;

namespace AIStudio;

internal sealed class Program
{
    public static RustService RUST_SERVICE = null!;
    public static Encryption ENCRYPTION = null!;
    public static string API_TOKEN = null!;
    public static IServiceProvider SERVICE_PROVIDER = null!;
    public static ILoggerFactory LOGGER_FACTORY = null!;
    public static DatabaseClientProvider DATABASE_CLIENT_PROVIDER = null!;
    
    public static async Task Main()
    {
        #if DEBUG
        // Read the environment variables from the .env file:
        var envFilePath = Path.Combine("..", "..", "startup.env");
        await EnvFile.Apply(envFilePath);
        #endif
        
        // Read the secret key for the IPC from the AI_STUDIO_SECRET_KEY environment variable:
        var secretPasswordEncoded = Environment.GetEnvironmentVariable("AI_STUDIO_SECRET_PASSWORD");
        if(string.IsNullOrWhiteSpace(secretPasswordEncoded))
        {
            Console.WriteLine("Error: The AI_STUDIO_SECRET_PASSWORD environment variable is not set.");
            return;
        }

        var secretPassword = Convert.FromBase64String(secretPasswordEncoded);
        var secretKeySaltEncoded = Environment.GetEnvironmentVariable("AI_STUDIO_SECRET_KEY_SALT");
        if(string.IsNullOrWhiteSpace(secretKeySaltEncoded))
        {
            Console.WriteLine("Error: The AI_STUDIO_SECRET_KEY_SALT environment variable is not set.");
            return;
        }

        var secretKeySalt = Convert.FromBase64String(secretKeySaltEncoded);
        
        var certificateFingerprint = Environment.GetEnvironmentVariable("AI_STUDIO_CERTIFICATE_FINGERPRINT");
        if(string.IsNullOrWhiteSpace(certificateFingerprint))
        {
            Console.WriteLine("Error: The AI_STUDIO_CERTIFICATE_FINGERPRINT environment variable is not set.");
            return;
        }
        
        var rustApiPort = Environment.GetEnvironmentVariable("AI_STUDIO_API_PORT");
        if(string.IsNullOrWhiteSpace(rustApiPort))
        {
            Console.WriteLine("Error: The AI_STUDIO_API_PORT environment variable is not set.");
            return;
        }
        
        var apiToken = Environment.GetEnvironmentVariable("AI_STUDIO_API_TOKEN");
        if(string.IsNullOrWhiteSpace(apiToken))
        {
            Console.WriteLine("Error: The AI_STUDIO_API_TOKEN environment variable is not set.");
            return;
        }
        
        API_TOKEN = apiToken;

        var uiToken = Environment.GetEnvironmentVariable(AppAccessPolicy.UI_TOKEN_ENVIRONMENT_VARIABLE);
        if(string.IsNullOrWhiteSpace(uiToken))
        {
            Console.WriteLine($"Error: The {AppAccessPolicy.UI_TOKEN_ENVIRONMENT_VARIABLE} environment variable is not set.");
            return;
        }

        using var rust = new RustService(rustApiPort, certificateFingerprint);
        var appPort = await rust.GetAppPort();
        if(appPort == 0)
        {
            Console.WriteLine("Error: Failed to get the app port from Rust.");
            return;
        }
        
        var runtimeInfo = await rust.GetRuntimeInfo();
        var tauriDataDirectory = await rust.GetDataDirectory();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.ConfigureKestrel(kestrelServerOptions =>
        {
            kestrelServerOptions.ConfigureEndpointDefaults(listenOptions =>
            {
                listenOptions.Protocols = HttpProtocols.Http1AndHttp2AndHttp3;
            });
        });
        
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Debug);
        builder.Logging.AddFilter("Microsoft", LogLevel.Information);
        builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
        builder.Logging.AddFilter("Microsoft.AspNetCore.Routing.EndpointMiddleware", LogLevel.Warning);
        builder.Logging.AddFilter("Microsoft.AspNetCore.StaticFiles", LogLevel.Warning);
        builder.Logging.AddFilter("MudBlazor", LogLevel.Information);
        builder.Logging.AddConsole(options =>
        {
            options.FormatterName = TerminalLogger.FORMATTER_NAME;
        }).AddConsoleFormatter<TerminalLogger, ConsoleFormatterOptions>();

        if(runtimeInfo.LinuxPackageType is LinuxPackageType.FLATPAK)
        {
            try
            {
                if(string.IsNullOrWhiteSpace(tauriDataDirectory))
                    throw new InvalidOperationException("Rust returned an empty Tauri data directory.");

                var dataProtectionKeysDirectory = Path.Combine(tauriDataDirectory, "data-protection-keys");
                Directory.CreateDirectory(dataProtectionKeysDirectory);
                var writeTestPath = Path.Combine(dataProtectionKeysDirectory, $".write-test-{Guid.NewGuid():N}");
                using (new FileStream(writeTestPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
                {
                }

                builder.Services.AddDataProtection()
                    .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysDirectory))
                    .SetApplicationName("org.mindworkai.AIStudio");
            }
            catch(Exception exception)
            {
                Console.WriteLine($"Error: Failed to configure Flatpak data-protection keys in the Tauri data directory: {exception.Message}");
                return;
            }
        }

        builder.Services.AddMudExtensions();
        builder.Services.AddMudServices(config =>
        {
            config.SnackbarConfiguration.PositionClass = Defaults.Classes.Position.BottomLeft;
            config.SnackbarConfiguration.PreventDuplicates = false;
            config.SnackbarConfiguration.NewestOnTop = false;
            config.SnackbarConfiguration.ShowCloseIcon = true;
            config.SnackbarConfiguration.VisibleStateDuration = 6_000; //milliseconds aka 6 seconds
            config.SnackbarConfiguration.HideTransitionDuration = 500;
            config.SnackbarConfiguration.ShowTransitionDuration = 500;
            config.SnackbarConfiguration.SnackbarVariant = Variant.Outlined;

            // Since MudBlazor 9, a click outside an open menu or select also reaches the page behind
            // it. We keep both modal, so that such a click only closes them:
            config.PopoverOptions.ModalOverlay = true;
        });

        builder.Services.AddMudMarkdownServices();

        //
        // Code blocks in Markdown take their colors from the palettes, see MudMarkdownThemeProvider in the
        // main layout. Their backgrounds stay those of the code blocks before, so that a code block still
        // stands out against a white card:
        //
        builder.Services.AddSingleton(new MudTheme
        {
            PaletteLight = new MudMarkdownPaletteLight { CodeHighlight = MudCodeHighlightThemes.Light.LightPlus with { Background = "#F0F0F0" } },
            PaletteDark = new MudMarkdownPaletteDark { CodeHighlight = MudCodeHighlightThemes.Dark.DarkPlus with { Background = "#444444" } },
        });
        builder.Services.AddSingleton(MessageBus.INSTANCE);
        builder.Services.AddSingleton(rust);
        builder.Services.AddSingleton(typeof(RuntimeInfoResponse), runtimeInfo);
        builder.Services.AddMudMarkdownClipboardService<MarkdownClipboardService>();
        builder.Services.AddSingleton<SettingsManager>();
        builder.Services.AddSingleton<AIGeneratedContentDisclosureService>();
        builder.Services.AddSingleton<PromptInjectionGuardService>();
        builder.Services.AddSingleton<ModelImageService>();
        builder.Services.AddSingleton<ToolSettingsService>();
        builder.Services.AddSingleton<WebDocumentReader>();
        builder.Services.AddSingleton<WebPageRetrievalService>();
        builder.Services.AddSingleton<WebContentImportService>();
        builder.Services.AddSingleton<SearchHitReader>();
        builder.Services.AddSingleton<IToolImplementation, ReadWebPageTool>();
        builder.Services.AddSingleton<IToolImplementation, ConfluenceSearchTool>();
        builder.Services.AddSingleton<IWebSearchBackend, SearXNGSearchBackend>();
        builder.Services.AddSingleton<IWebSearchBackend, StaanSearchBackend>();
        builder.Services.AddSingleton<IWebSearchBackend, TavilySearchBackend>();
        builder.Services.AddSingleton<IToolImplementation, WebSearchTool>();
        builder.Services.AddSingleton<IToolImplementation, SemanticSearchTool>();
        builder.Services.AddSingleton<IToolImplementation, AskAboutAttachedImageTool>();
        builder.Services.AddSingleton<IToolImplementation, SearchMailsTool>();
        builder.Services.AddSingleton<IToolImplementation, ReadMailTool>();
        builder.Services.AddSingleton<IToolImplementation, CheckMailTrustTool>();
        builder.Services.AddSingleton<IToolImplementation, CountMailsTool>();
        builder.Services.AddSingleton<IToolImplementation, ListMailFoldersTool>();
        builder.Services.AddSingleton<IToolCollection, MailboxToolCollection>();
        builder.Services.AddSingleton<IToolImplementation, MarkMailsTool>();
        builder.Services.AddSingleton<IToolImplementation, MoveMailsTool>();
        builder.Services.AddSingleton<IToolImplementation, DeleteMailsTool>();
        builder.Services.AddSingleton<IToolImplementation, CreateMailFolderTool>();
        builder.Services.AddSingleton<IToolImplementation, RenameMailFolderTool>();
        builder.Services.AddSingleton<IToolCollection, MailboxChangeToolCollection>();
        builder.Services.AddSingleton<MathComputationService>();
        builder.Services.AddSingleton<IToolImplementation, CalculateTool>();
        builder.Services.AddSingleton<IToolImplementation, ComputeSymbolicallyTool>();
        builder.Services.AddSingleton<IToolImplementation, LinearAlgebraTool>();
        builder.Services.AddSingleton<IToolImplementation, LookUpFormulaTool>();
        builder.Services.AddSingleton<IToolCollection, MathematicsToolCollection>();
        builder.Services.AddSingleton<IToolImplementation, FinancialMathematicsTool>();
        builder.Services.AddSingleton<IToolImplementation, AmortizationScheduleTool>();
        builder.Services.AddSingleton<IToolImplementation, DepreciationScheduleTool>();
        builder.Services.AddSingleton<IToolCollection, BusinessMathematicsToolCollection>();
        builder.Services.AddSingleton<IToolImplementation, ReadResultTool>();
        builder.Services.AddSingleton<IToolImplementation, ShowResultTool>();
        builder.Services.AddSingleton<IToolImplementation, RenderChartTool>();
        builder.Services.AddSingleton<IToolImplementation, FindFilesTool>();
        builder.Services.AddSingleton<IToolImplementation, GetFileOutlineTool>();
        builder.Services.AddSingleton<IToolImplementation, ReadFileTool>();
        builder.Services.AddSingleton<IToolImplementation, SearchInFileTool>();
        builder.Services.AddSingleton<IToolImplementation, ReadImageTool>();
        builder.Services.AddSingleton<IToolImplementation, TranscribeMediaTool>();
        builder.Services.AddSingleton<IToolCollection, FilesToolCollection>();
        builder.Services.AddSingleton(_ => WriteFolder.FindDefault(runtimeInfo.LinuxPackageType));
        builder.Services.AddSingleton<IToolImplementation, WriteFileTool>();
        builder.Services.AddSingleton<IToolImplementation, CreateDocumentTool>();
        builder.Services.AddSingleton<IToolImplementation, CreateTableTool>();
        builder.Services.AddSingleton<IToolCollection, FileWritingToolCollection>();
        builder.Services.AddSingleton<IToolImplementation, DescribeDocumentTemplateTool>();
        builder.Services.AddSingleton<IScholarlyBackend, ArxivDatabase>();
        builder.Services.AddSingleton<ScholarlyDatabases>();
        builder.Services.AddSingleton<ScholarlyDocumentCache>();
        builder.Services.AddSingleton<PaperLibrary>();
        builder.Services.AddSingleton<IToolImplementation, SearchLiteratureTool>();
        builder.Services.AddSingleton<IToolImplementation, ReadPaperTool>();
        builder.Services.AddSingleton<IToolCollection, ScientificLiteratureToolCollection>();
        builder.Services.AddSingleton<IToolImplementation, SearchToolsTool>();
        builder.Services.AddSingleton<IToolImplementation, SubmitPlanTool>();
        builder.Services.AddSingleton<IToolImplementation, SubmitReportTool>();
        builder.Services.AddSingleton<IToolImplementation, DelegateTasksTool>();
        builder.Services.AddSingleton<IToolImplementation, UpdatePlanStepTool>();
        builder.Services.AddSingleton<IToolImplementation, AskUserTool>();
        builder.Services.AddSingleton<IToolImplementation, ReadMaterialTool>();
        builder.Services.AddSingleton<IToolImplementation, ListMaterialsTool>();
        builder.Services.AddSingleton<IToolSource, CodeToolSource>();
        builder.Services.AddSingleton<ToolRegistry>();
        builder.Services.AddSingleton<ToolExecutor>();
        builder.Services.AddSingleton<ContextWindowRoom>();
        builder.Services.AddSingleton<WebDocumentAttacher>();
        builder.Services.AddSingleton<IToolCallingLoop, ToolCallingLoop>();
        builder.Services.AddSingleton<ToolRunConsentService>();
        builder.Services.AddSingleton<ThreadSafeRandom>();
        builder.Services.AddSingleton<AIJobService>();
        builder.Services.AddSingleton<AssistantSessionService>();
        builder.Services.AddSingleton<LastContentModeService>();
        builder.Services.AddSingleton<LastOpenChatService>();
        builder.Services.AddSingleton<VoiceRecordingAvailabilityService>();
        builder.Services.AddSingleton<GlobalShortcutService>();
        builder.Services.AddSingleton<MediaTranscriptionService>();
        builder.Services.AddSingleton<FileTranscriptService>();
        builder.Services.AddSingleton<ConversationTokenCounter>();
        builder.Services.AddSingleton<ChatCompressionService>();
        builder.Services.AddSingleton<VisualBriefingArtifactService>();
        builder.Services.AddSingleton<VisualBriefingStore>();
        builder.Services.AddSingleton<VisualBriefingBuildProgressService>();
        builder.Services.AddSingleton<VisualBriefingBuildOrchestrator>();
        builder.Services.AddSingleton<VisualBriefingPreviewTokenService>();
        builder.Services.AddSingleton<IMediaTranscriptStorage, VisualBriefingTranscriptStorage>();
        builder.Services.AddSingleton<AgentStorage>();
        builder.Services.AddSingleton<AgentMaterialStore>();
        builder.Services.AddSingleton<IAgentHarness, BusinessTeamHarness>();
        builder.Services.AddSingleton<IAgentHarnessSource, CodeAgentHarnessSource>();
        builder.Services.AddSingleton<AgentHarnessRegistry>();
        builder.Services.AddSingleton<AgentTeamReadinessService>();
        builder.Services.AddSingleton<AgentRoleProviderResolver>();
        builder.Services.AddSingleton<BeyondFactsLabStore>();
        builder.Services.AddSingleton<BflConversationService>();
        builder.Services.AddSingleton<BflWorkStateGenerator>();
        builder.Services.AddSingleton<BflFieldSuggestionGenerator>();
        builder.Services.AddSingleton<BflResultGenerator>();
        builder.Services.AddSingleton<BflWebResearchConsent>();
        builder.Services.AddSingleton<BflResearchRunner>();
        builder.Services.AddSingleton<BflStoryTeller>();
        builder.Services.AddSingleton<BflMaterialService>();
        builder.Services.AddSingleton<ModelComparisonStore>();
        builder.Services.AddSingleton<ModelComparisonSeriesJudge>();
        builder.Services.AddSingleton<EmbeddedChatService>();
        builder.Services.AddSingleton<PluginInstallService>();
        builder.Services.AddSingleton<UpdatePolicy>();
        builder.Services.AddSingleton<NewestInstalledVersion>();
        builder.Services.AddSingleton<AssistantPluginGenerationService>();
        builder.Services.AddSingleton<DataSourceService>();
        builder.Services.AddSingleton<DataSourceDescriptionService>();
        builder.Services.AddSingleton<DataSourceEmbeddingService>();
        builder.Services.AddSingleton<DataBackupService>();
        builder.Services.AddSingleton<DataRestoreService>();
        builder.Services.AddSingleton<LocalIndexSearchService>();
        builder.Services.AddSingleton<DataSourceLocalRetrievalService>();
        builder.Services.AddSingleton<MailboxRetrievalService>();
        builder.Services.AddSingleton<MailboxChangeService>();
        builder.Services.AddSingleton<MailboxFolderService>();
        builder.Services.AddSingleton<MailMarkingReader>();
        builder.Services.AddSingleton<MailWebImages>();
        builder.Services.AddSingleton<DirectChatService>();
        builder.Services.AddScoped<AssistantLaunchService>();
        builder.Services.AddScoped<PandocAvailabilityService>();
        
        // Stateless: every method works on its arguments alone, so one instance serves everyone.
        builder.Services.AddSingleton<HTMLParser>();
        builder.Services.AddSingleton<AIOperationProviderResolver>();
        builder.Services.AddSingleton<TextContentCleaningOperation>();
        builder.Services.AddSingleton<DataSourceChoiceOperation>();
        builder.Services.AddSingleton<RetrievalContextValidationOperation>();
        builder.Services.AddSingleton<PluginAuditOperation>();
        builder.Services.AddSingleton<ConversationSummaryOperation>();
        builder.Services.AddSingleton<DocumentStructureAnalysisOperation>();
        builder.Services.AddSingleton<IAIOperation<DocumentStructureAnalysisRequest, DocumentStructureAnalysisResult>>(services => services.GetRequiredService<DocumentStructureAnalysisOperation>());
        builder.Services.AddSingleton<DocumentTemplateFillingOperation>();
        builder.Services.AddSingleton<IAIOperation<DocumentTemplateFillingRequest, DocumentTemplateFillingResult>>(services => services.GetRequiredService<DocumentTemplateFillingOperation>());
        builder.Services.AddSingleton<ImageDescriptionOperation>();
        builder.Services.AddSingleton<IAIOperation<ImageDescriptionRequest, ImageDescriptionResult>>(services => services.GetRequiredService<ImageDescriptionOperation>());
        builder.Services.AddSingleton<ImageQuestionOperation>();
        builder.Services.AddSingleton<IAIOperation<ImageQuestionRequest, ImageQuestionResult>>(services => services.GetRequiredService<ImageQuestionOperation>());
        builder.Services.AddSingleton<MailTrustOperation>();
        builder.Services.AddSingleton<IAIOperation<MailTrustRequest, MailTrustResult>>(services => services.GetRequiredService<MailTrustOperation>());
        builder.Services.AddSingleton<ImageDescriptionService>();
        builder.Services.AddSingleton<MailTrustService>();
        builder.Services.AddSingleton<AttachedImageService>();
        builder.Services.AddSingleton<DocumentTemplateStructureService>();
        builder.Services.AddSingleton<DocumentTemplateFillingService>();
        builder.Services.AddTransient<AssistantPluginAuditService>();
        builder.Services.AddHostedService<UpdateService>();
        builder.Services.AddHostedService<TemporaryChatService>();
        builder.Services.AddHostedService<ProvenanceCleanupService>();
        builder.Services.AddHostedService<DocumentTemplateAnalysisCleanupService>();
        builder.Services.AddHostedService<UnusedFilesCleanupService>();
        builder.Services.AddHostedService<DataRestoreFollowUpService>();

        // Compatibility shim, see documentation/compatibility-shims/2026-10-relative-data-paths.md. Remove after 2027-04-14:
        builder.Services.AddHostedService<RelativeDataPathsMigrationService>();

        builder.Services.AddHostedService<EnterpriseEnvironmentService>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<DataSourceEmbeddingService>());
        builder.Services.AddSingleton<DatabaseClientProvider>();
        builder.Services.AddHostedService<GlobalShortcutService>(serviceProvider => serviceProvider.GetRequiredService<GlobalShortcutService>());
        builder.Services.AddHostedService<InterfaceSizeService>();
        builder.Services.AddSingleton<ModelListingService>();
        builder.Services.AddHostedService<RustAvailabilityMonitorService>();
        builder.Services.AddSingleton<NativeShareService>();
        builder.Services.AddScoped<PluginShareService>();

        //
        // One circuit state per circuit, and the handler which keeps it up to date. Both are scoped,
        // because the circuit is the scope: every browser window gets its own pair.
        //
        builder.Services.AddScoped<CircuitStateService>();
        builder.Services.AddScoped<CircuitHandler, AIStudioCircuitHandler>();
        
        // ReSharper disable AccessToDisposedClosure
        builder.Services.AddHostedService<RustService>(_ => rust);
        // ReSharper restore AccessToDisposedClosure
        
        builder.Services.AddRazorComponents()
            .AddInteractiveServerComponents(options =>
            {
                //
                // We keep disconnected circuits for a long time on purpose: when the machine goes to
                // sleep, the WebView loses its connection. Without this retention period, the user would
                // return to a lost app state after waking up the machine (cf. issue #849). Since AI Studio
                // is a single-user desktop app, at most two circuits are retained, which bounds the memory
                // this costs us.
                //
                options.DisconnectedCircuitRetentionPeriod = TimeSpan.FromDays(30);
                options.DisconnectedCircuitMaxRetained = 2;
            })
            .AddHubOptions(options =>
            {
                options.MaximumReceiveMessageSize = null;
                options.ClientTimeoutInterval = TimeSpan.FromSeconds(120);
                options.HandshakeTimeout = TimeSpan.FromSeconds(30);
                options.KeepAliveInterval = TimeSpan.FromSeconds(30);
            });

        // For absolute URLs only. The app reads its own files through WebRootFiles:
        builder.Services.AddSingleton(new HttpClient());
        builder.Services.AddSingleton<WebRootFiles>();

        //
        // We listen on the IPv4 loopback address only, where the app window goes. With localhost, the
        // server would listen on the IPv6 loopback address as well, and a client which resolves
        // localhost could end up with another process holding that port there.
        //
        builder.WebHost.UseUrls($"http://127.0.0.1:{appPort}");
        builder.Services.Configure<HostFilteringOptions>(AppAccessPolicy.ConfigureHostFiltering);
        builder.Services.AddSingleton(new AppAccessPolicy(appPort, uiToken));

        #if DEBUG
        builder.WebHost.UseWebRoot("wwwroot");
        builder.WebHost.UseStaticWebAssets();
        #endif

        // Execute the builder to get the app:
        var app = builder.Build();

        // Get the logging factory for e.g., static classes:
        LOGGER_FACTORY = app.Services.GetRequiredService<ILoggerFactory>();
        MessageBus.INSTANCE.Initialize(LOGGER_FACTORY.CreateLogger<MessageBus>());
        
        // Get a program logger:
        var programLogger = app.Services.GetRequiredService<ILogger<Program>>();
        programLogger.LogInformation("Starting the AI Studio server.");

        // Before any service runs, since emptying the temporary folder deletes what an operation writes there:
        var temporaryFilesLogger = LOGGER_FACTORY.CreateLogger(nameof(TemporaryFiles));
        TemporaryFiles.Initialize(tauriDataDirectory, temporaryFilesLogger);

        //
        // Observe tasks whose exceptions nobody awaited. We register this before the server starts:
        // otherwise, everything the startup does — the plugin system, the first message bus traffic —
        // would fault outside of this handler. The sender of such a task says nothing about where it
        // came from, which is why we log each inner exception with its own stack trace.
        //
        TaskScheduler.UnobservedTaskException += (sender, taskArgs) =>
        {
            programLogger.LogError(taskArgs.Exception, $"Unobserved task exception by sender '{sender ?? "n/a"}'.");
            foreach (var innerException in taskArgs.Exception.Flatten().InnerExceptions)
                programLogger.LogError(innerException, $"Unobserved task exception detail: {innerException.GetType().FullName}.");

            taskArgs.SetObserved();
        };

        // Store the service provider (DI). We need it later for some classes,
        // which are not part of the request pipeline:
        SERVICE_PROVIDER = app.Services;

        // The texts of TA() address the person as the app settings say:
        var settingsForTexts = app.Services.GetRequiredService<SettingsManager>();
        I18N.UseAddressFormOf(() => settingsForTexts.ConfigurationData.App.AddressForm);

        // Initialize the encryption service:
        programLogger.LogInformation("Initializing the encryption service.");
        var encryptionLogger = app.Services.GetRequiredService<ILogger<Encryption>>();
        var encryption = new Encryption(encryptionLogger, secretPassword, secretKeySalt);
        var encryptionInitializer = encryption.Initialize();

        // Set the logger for the Rust service:
        programLogger.LogInformation("Initializing the Rust service.");
        var rustLogger = app.Services.GetRequiredService<ILogger<RustService>>();
        rust.SetLogger(rustLogger);
        rust.SetEncryptor(encryption);
        TerminalLogger.SetRustService(rust);

        RUST_SERVICE = rust;
        ENCRYPTION = encryption;
        
        DATABASE_CLIENT_PROVIDER = app.Services.GetRequiredService<DatabaseClientProvider>();

        //
        // These two come first, so that no request reaches anything else without passing them. We add
        // the host filtering ourselves instead of relying on the defaults of ASP.NET Core to do so:
        //
        app.UseHostFiltering();
        app.UseMiddleware<AppAccessMiddleware>();

        // Comes next, so that every page and every file carries the policy:
        app.UseMiddleware<AppContentSecurityMiddleware>();

        programLogger.LogInformation("Initialize internal file system.");
        app.Use(Redirect.HandlerContentAsync);
        app.Use(FileHandler.HandlerAsync);

#if DEBUG
        app.UseStaticFiles();
        app.UseDeveloperExceptionPage();
#else
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = app.Services.GetRequiredService<WebRootFiles>().FileProvider,
            RequestPath = string.Empty,
        });
#endif

        app.UseAntiforgery();

        // Serves committed briefing revisions to the assistant's live preview iframe:
        app.MapVisualBriefingPreview();

        app.MapRazorComponents<App>()
            .AddInteractiveServerRenderMode();

        var serverTask = app.RunAsync();
        programLogger.LogInformation("Server was started successfully.");

        await encryptionInitializer;
        await rust.AppIsReady();
        programLogger.LogInformation("The AI Studio server is ready.");

        await serverTask;
        TemporaryFiles.Clear(temporaryFilesLogger);

        RUST_SERVICE.Dispose();
        DATABASE_CLIENT_PROVIDER.Dispose();
        PluginFactory.Dispose();
        programLogger.LogInformation("The AI Studio server was stopped.");
    }
}