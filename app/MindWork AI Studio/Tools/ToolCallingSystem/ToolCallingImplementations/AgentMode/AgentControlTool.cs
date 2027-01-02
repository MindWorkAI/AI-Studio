using System.Text.Json;

using AIStudio.Agents.Runtime;
using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.AgentMode;

/// <summary>
/// A tool with which the model of an agent team steers the work itself, such as one which hands in a report.
/// </summary>
/// <remarks>
/// A role names its control tools, and only its runs get them, see AgentRoleDefinition.ControlToolIds. Nobody selects
/// them, switches them off, or confirms their calls. See "Control Tools" in documentation/Tools.md.
/// </remarks>
/// <param name="settingsManager">The settings, which say whether the agent team is switched on.</param>
public abstract class AgentControlTool(SettingsManager settingsManager) : IToolImplementation
{
    private static readonly IReadOnlySet<string> NO_ARGUMENT_NAMES = new HashSet<string>(StringComparer.Ordinal);

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(AgentControlTool).Namespace, nameof(AgentControlTool));

    /// <summary>
    /// The ID of the tool, which is its name for the model as well.
    /// </summary>
    protected abstract string ToolId { get; }

    /// <summary>
    /// What the tool does, for the model.
    /// </summary>
    protected abstract string DescriptionForModel { get; }

    /// <summary>
    /// When and how the model uses the tool, for its system prompt.
    /// </summary>
    protected abstract string Instructions { get; }

    /// <summary>
    /// The arguments of the tool.
    /// </summary>
    protected abstract ToolParameterSchemaBuilder Parameters { get; }

    /// <inheritdoc />
    public string ImplementationKey => this.ToolId;

    /// <inheritdoc />
    public ToolDefinition GetDefinition() => new()
    {
        Id = this.ToolId,
        ImplementationKey = this.ToolId,
        Activation = ToolActivation.HARNESS,
        VisibleIn = new()
        {
            AllowedComponents = [Components.AGENT_MODE],
        },

        // What a call brings in says itself which provider may read it:
        MinimumProviderConfidence = ConfidenceLevel.NONE,
        SystemPromptInstructions = this.Instructions,
        Function = new()
        {
            Name = this.ToolId,
            DescriptionForLLM = this.DescriptionForModel,
            Parameters = this.Parameters.Build(),
        },
    };

    /// <summary>
    /// The instructions as they fit one run, e.g., with the roles of its team.
    /// </summary>
    /// <param name="run">The run.</param>
    protected virtual string InstructionsFor(IAgentRun run) => this.Instructions;

    /// <summary>
    /// The arguments as they fit one run, e.g., with the IDs of the roles of its team.
    /// </summary>
    /// <param name="run">The run.</param>
    protected virtual ToolParameterSchemaBuilder ParametersFor(IAgentRun run) => this.Parameters;

    /// <inheritdoc />
    public ValueTask<ToolFunctionDefinition?> ResolveFunctionAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default) =>
        ValueTask.FromResult(context.ChatThread.RuntimeToolHarness is IAgentRun run ? definition.Function with { Parameters = this.ParametersFor(run).Build() } : null);

    /// <inheritdoc />
    public virtual ValueTask<string> ResolveSystemPromptInstructionsAsync(ToolDefinition definition, ToolResolutionContext context, CancellationToken token = default) =>
        ValueTask.FromResult(context.ChatThread.RuntimeToolHarness is IAgentRun run ? this.InstructionsFor(run) : definition.SystemPromptInstructions);

    /// <inheritdoc />
    public abstract string Icon { get; }

    /// <inheritdoc />
    public bool IsAvailable => PreviewFeatures.PRE_AGENT_MODE_2027.IsEnabled(settingsManager);

    /// <inheritdoc />
    /// <remarks>
    /// The call stays within AI Studio. Where another run continues with what it holds, the restrictions of this one go along.
    /// </remarks>
    public ToolOutboundData OutboundData => ToolOutboundData.NONE;

    /// <inheritdoc />
    public IReadOnlySet<string> SensitiveTraceArgumentNames => NO_ARGUMENT_NAMES;

    /// <inheritdoc />
    public virtual IReadOnlySet<string> ContentTraceArgumentNames => NO_ARGUMENT_NAMES;

    /// <inheritdoc />
    public virtual ToolResultFiltering ResultFiltering => ToolResultFiltering.NONE;

    /// <inheritdoc />
    public abstract string GetDisplayName();

    /// <inheritdoc />
    public abstract string GetDescription();

    /// <inheritdoc />
    public abstract ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default);

    /// <inheritdoc />
    public abstract Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default);

    /// <summary>
    /// Finds the run a call was made in.
    /// </summary>
    /// <param name="chatThread">The thread of the call.</param>
    /// <returns>The run.</returns>
    /// <exception cref="ToolExecutionBlockedException">No run drives the thread.</exception>
    protected static IAgentRun GetRun(ChatThread chatThread) => chatThread.RuntimeToolHarness as IAgentRun
        ?? throw new ToolExecutionBlockedException(TB("This tool works only within a task of the agent team, so AI Studio did not run it."));
}