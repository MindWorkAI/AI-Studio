using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tools;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// What every test of the tool registry needs: settings of its own, a registry around test tools,
/// and providers which can or cannot use them.
/// </summary>
/// <remarks>
/// The settings are reached through Program.SERVICE_PROVIDER, see below, which is why every fixture
/// deriving from this has to be marked as not parallelizable.
/// </remarks>
public abstract class ToolRegistryTestBase
{
    protected const string TOOL_ID = "test_tool";
    protected const string REQUIRED_SETTING = "endpoint";

    private RustService rustService = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;

    protected SettingsManager SettingsManager { get; private set; } = null!;

    [SetUp]
    public void CreateSettings()
    {
        // Only builds its HTTP clients. Nothing connects, as long as no tool reads a secret:
        this.rustService = new RustService("1", "unused");
        this.SettingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService);

        // Self-hosted providers are trusted highly, all others moderately:
        this.SettingsManager.ConfigurationData.Confidence.ConfidenceScheme = ConfidenceSchemes.TRUST_ALL;

        //
        // The managed configuration asks for the settings through the application's service
        // provider rather than taking them as an argument, see ConfigMetaBase.SettingsManagerAccess.
        // Reading the tool's required confidence goes through it, so the settings of this test have
        // to be the ones found there, and only while this test runs:
        //
        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(this.SettingsManager).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;
    }

    [TearDown]
    public void RestoreApplicationState()
    {
        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        this.serviceProvider.Dispose();
        this.rustService.Dispose();
    }

    protected ToolRegistry CreateRegistry(params TestTool[] tools) => this.CreateRegistry([], tools);

    protected ToolRegistry CreateRegistry(IReadOnlyList<IToolCollection> collections, params TestTool[] tools) => this.CreateRegistry([new CodeToolSource(tools, collections)]);

    protected ToolRegistry CreateRegistry(IEnumerable<IToolSource> sources) => new(sources, this.SettingsManager, this.CreateToolSettingsService(), NullLogger<ToolRegistry>.Instance);

    protected ToolSettingsService CreateToolSettingsService() => new(this.SettingsManager, this.rustService, NullLogger<ToolSettingsService>.Instance);

    /// <summary>
    /// A tool executor around the settings of this test.
    /// </summary>
    /// <param name="runtime">What filters a result for prompt injections; when left out, a runtime which cannot be reached.</param>
    /// <param name="logger">What the executor writes to; when left out, nowhere.</param>
    /// <param name="registry">Where the executor reads the minimum provider confidence of a tool; when left out, a registry without tools.</param>
    protected ToolExecutor CreateToolExecutor(RustService? runtime = null, ILogger<ToolExecutor>? logger = null, ToolRegistry? registry = null) => new(this.CreateToolSettingsService(), registry ?? this.CreateRegistry(), new PromptInjectionGuardService(runtime ?? this.rustService, this.SettingsManager, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance), logger ?? NullLogger<ToolExecutor>.Instance);

    /// <summary>
    /// Offers the given tools to a model right away, as they are defined.
    /// </summary>
    protected static ToolOffer OfferOf(params IToolImplementation[] tools) => ToolOffer.Direct([..tools.Select(tool => new RunnableTool(tool.GetDefinition(), tool))]);

    protected ToolResolutionContext ContextFor(AIStudio.Settings.Provider provider) => new()
    {
        Provider = provider,
        Component = AIStudio.Tools.Components.CHAT,
        ProviderConfidence = provider.UsedLLMProvider.GetConfidence(this.SettingsManager).Level,
        ChatThread = new ChatThread(),
    };

    protected static ToolDefinition Definition(string toolId = TOOL_ID, ConfidenceLevel minimumConfidence = ConfidenceLevel.NONE, bool requiresSetting = false, bool visibleInChat = true, ToolActivation activation = ToolActivation.SELECTION) => new()
    {
        Id = toolId,
        ImplementationKey = toolId,
        MinimumProviderConfidence = minimumConfidence,
        VisibleIn = new() { Chat = visibleInChat },
        Activation = activation,
        SettingsSchema = requiresSetting
            ? ToolSettingsSchemaBuilder.Create().Required(REQUIRED_SETTING).Build()
            : ToolSettingsSchemaBuilder.Create().Build(),
        Function = new()
        {
            Name = toolId,
            DescriptionForLLM = "A tool for tests.",
            Parameters = ToolParameterSchemaBuilder.Create().Build(),
        },
    };

    // Self-hosted, so highly trusted, and able to call functions no matter what the rules say:
    protected static AIStudio.Settings.Provider ToolCapableProvider() => new(0, "self-hosted", "Self-hosted", LLMProviders.SELF_HOSTED, new Model("llama3.3:70b", null))
    {
        CapabilityOverrides = new() { FunctionCalling = true },
    };

    protected static AIStudio.Settings.Provider LessTrustedProvider() => new(1, "cloud", "Cloud", LLMProviders.OPEN_AI, new Model("gpt-5", null))
    {
        CapabilityOverrides = new() { FunctionCalling = true },
    };

    /// <summary>
    /// A tool which offers and returns what it is told to.
    /// </summary>
    /// <param name="definition">What the tool is.</param>
    /// <param name="resolve">What it offers per request; when left out, its function as defined.</param>
    /// <param name="execute">What a call returns; when left out, an empty result.</param>
    /// <param name="resolveInstructions">What it adds to the system prompt per request; when left out, its instructions as defined.</param>
    protected sealed class TestTool(ToolDefinition definition, Func<ToolDefinition, ToolFunctionDefinition?>? resolve = null, Func<ToolExecutionContext, ToolExecutionResult>? execute = null, Func<ToolDefinition, string>? resolveInstructions = null) : IToolImplementation
    {
        public int ResolveCount { get; private set; }

        /// <summary>
        /// Where the tool sends data; when left out, the most open kind, as for every tool which says nothing.
        /// </summary>
        public ToolOutboundData OutboundData { get; init; } = ToolOutboundData.MODEL_CHOSEN_ADDRESSES;

        public bool EnforcesOutboundDataRestriction { get; init; }

        /// <summary>
        /// Who filters what the tool returns; when left out, nobody, as for every tool which says nothing.
        /// </summary>
        public ToolResultFiltering ResultFiltering { get; init; } = ToolResultFiltering.NONE;

        /// <summary>
        /// How long a call may take; when left out, as long as it takes.
        /// </summary>
        public TimeSpan? ExecutionTimeout { get; init; }

        /// <summary>
        /// What a call does instead of what the constructor says, for a call which has to take its time; when left out, nothing.
        /// </summary>
        public Func<CancellationToken, Task<ToolExecutionResult>>? ExecuteSlowly { get; init; }

        /// <summary>
        /// How firmly the tool insists on confirmation; when left out, as the mode says, as for most tools.
        /// </summary>
        public ToolApprovalRequirement ApprovalRequirement { get; init; } = ToolApprovalRequirement.BY_MODE;

        /// <summary>
        /// Whether the tool exempts every call from confirmation, as Read Web Page does for an address the model
        /// was given; when left out, none, as for most tools.
        /// </summary>
        public bool ExemptsEveryCallFromApproval { get; init; }

        public bool IsCallExemptFromApproval(JsonElement arguments, ChatThread chatThread) => this.ExemptsEveryCallFromApproval;

        /// <summary>
        /// Whether the tool exists right now. Settable, so a test can switch its preview off and on again.
        /// </summary>
        public bool IsAvailable { get; set; } = true;

        public string ImplementationKey => definition.ImplementationKey;

        public ToolDefinition GetDefinition() => definition;

        // Named after its ID, so a test can tell the tools apart wherever their names appear:
        public string GetDisplayName() => definition.Id;

        /// <summary>
        /// Whether each source of the content sets its own level; when left out, no, as for most tools.
        /// </summary>
        public PerSourceConfidence? PerSourceConfidence { get; init; }

        public PerSourceConfidence? GetPerSourceConfidence() => this.PerSourceConfidence;

        /// <summary>
        /// The defaults of the settings fields, by field name; when left out, none, as for a tool which names no default.
        /// </summary>
        public IReadOnlyDictionary<string, string> SettingsFieldDefaults { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

        public string? GetSettingsFieldDefaultValue(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => this.SettingsFieldDefaults.GetValueOrDefault(fieldName);

        public ValueTask<ToolFunctionDefinition?> ResolveFunctionAsync(ToolDefinition registeredDefinition, ToolResolutionContext context, CancellationToken token = default)
        {
            this.ResolveCount++;
            return ValueTask.FromResult(resolve is null ? registeredDefinition.Function : resolve(registeredDefinition));
        }

        /// <summary>
        /// The context the tool was last asked for its instructions in, or null before that.
        /// </summary>
        public ToolResolutionContext? LastInstructionsContext { get; private set; }

        public ValueTask<string> ResolveSystemPromptInstructionsAsync(ToolDefinition registeredDefinition, ToolResolutionContext context, CancellationToken token = default)
        {
            this.LastInstructionsContext = context;
            return ValueTask.FromResult(resolveInstructions is null ? registeredDefinition.SystemPromptInstructions : resolveInstructions(registeredDefinition));
        }

        /// <summary>
        /// The arguments whose values the trace hides; when left out, none.
        /// </summary>
        public IReadOnlySet<string> SensitiveTraceArgumentNames { get; init; } = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// The arguments which hold the content of a file, of which the trace keeps the length; when left out, none.
        /// </summary>
        public IReadOnlySet<string> ContentTraceArgumentNames { get; init; } = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// How the tool describes a call for its confirmation; when left out, not at all, as a tool which says nothing.
        /// </summary>
        public Func<JsonElement, ToolCallDescriptionContext, ToolCallDescription?>? Describe { get; init; }

        public ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default) =>
            ValueTask.FromResult(this.Describe?.Invoke(arguments, context));

        /// <summary>
        /// What the user may change about a call before confirming it; when left out, nothing, as for most tools.
        /// </summary>
        public Func<JsonElement, ToolCallDescriptionContext, ToolCallAdjustment?>? Adjust { get; init; }

        public ValueTask<ToolCallAdjustment?> GetCallAdjustmentAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default) =>
            ValueTask.FromResult(this.Adjust?.Invoke(arguments, context));

        /// <summary>
        /// How firmly the tool insists that a single call is confirmed; when left out, as for the tool itself.
        /// </summary>
        public Func<JsonElement, ToolCallDescriptionContext, ToolApprovalRequirement>? RequireForCall { get; init; }

        public ValueTask<ToolApprovalRequirement> GetCallApprovalRequirementAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default) =>
            ValueTask.FromResult(this.RequireForCall?.Invoke(arguments, context) ?? this.ApprovalRequirement);

        public Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
        {
            if (this.ExecuteSlowly is not null)
                return this.ExecuteSlowly(token);

            return Task.FromResult(execute is null ? new ToolExecutionResult() : execute(context));
        }
    }

    /// <summary>
    /// A tool collection which gathers the tools it is told to.
    /// </summary>
    /// <param name="id">The ID of the collection.</param>
    /// <param name="minimumConfidence">The confidence the collection asks for itself.</param>
    /// <param name="toolIds">The IDs of its tools.</param>
    protected sealed class TestCollection(string id, ConfidenceLevel minimumConfidence, params string[] toolIds) : IToolCollection
    {
        /// <summary>
        /// What the collection adds to the system prompt; when left out, nothing.
        /// </summary>
        public string SystemPromptInstructions { get; init; } = string.Empty;

        public ToolCollectionDefinition GetDefinition() => new()
        {
            Id = id,
            ToolIds = toolIds,
            MinimumProviderConfidence = minimumConfidence,
            SystemPromptInstructions = this.SystemPromptInstructions,
        };

        public string Icon => string.Empty;

        public string GetDisplayName() => id;

        public string GetDescription() => id;
    }
}