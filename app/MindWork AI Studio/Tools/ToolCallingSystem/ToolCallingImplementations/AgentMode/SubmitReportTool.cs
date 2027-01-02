using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Agents.Runtime;
using AIStudio.Agents.Sessions;
using AIStudio.Settings;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.AgentMode;

/// <summary>
/// Takes the report with which every run of an agent team ends, but the one which plans.
/// </summary>
/// <remarks>
/// The report goes to the run as the model wrote it, see AgentReport: the user may read it, and no model does before the
/// run stored it as a material.
/// </remarks>
/// <param name="settingsManager">The settings, which say whether the agent team is switched on.</param>
/// <param name="materialStore">The materials of the sessions.</param>
public sealed class SubmitReportTool(SettingsManager settingsManager, AgentMaterialStore materialStore) : AgentControlTool(settingsManager)
{
    private const string OUTCOME_ARGUMENT = "outcome";
    private const string SUMMARY_ARGUMENT = "summary";
    private const string REPORT_ARGUMENT = "report";

    /// <summary>
    /// How long the summary may be.
    /// </summary>
    internal const int MAX_SUMMARY_LENGTH = 1_000;

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(SubmitReportTool).Namespace, nameof(SubmitReportTool));

    /// <inheritdoc />
    protected override string ToolId => ToolSelectionRules.SUBMIT_REPORT_TOOL_ID;

    /// <inheritdoc />
    protected override string DescriptionForModel => "Hand in your report, which ends your work.";

    /// <inheritdoc />
    protected override string Instructions => BuildInstructions(isDeciding: false, isLeading: false);

    /// <inheritdoc />
    protected override string InstructionsFor(IAgentRun run) => BuildInstructions(run.IsReviewer(run.Role.Id), run.GetRolesToDelegateTo().Count > 0);

    private static string BuildInstructions(bool isDeciding, bool isLeading)
    {
        var outcomeRule = isLeading
            ? "`done` when every step of the plan is done or skipped, `partial` when something is missing, `failed` when there is no result at all."
            : "`done` when you did everything you were asked to, `partial` when something is missing, `failed` when you have nothing to show.";

        if (isDeciding)
            outcomeRule = "`approved` when the result can go to the user as it is, `needs_changes` when something has to change first. The report then says what exactly has to change, and why.";

        return $"""
                Always end your work with `{ToolSelectionRules.SUBMIT_REPORT_TOOL_ID}`, also when you could not do everything. Nobody reads anything else you write.
                - `{OUTCOME_ARGUMENT}`: {outcomeRule}
                - `{SUMMARY_ARGUMENT}`: the result in two or three sentences, by which others decide whether to read the report.
                - `{REPORT_ARGUMENT}`: everything the others need from you, in Markdown: findings, numbers with their units, and where each of them comes from, such as a web address, a file, or the ID of a material. Say plainly what is uncertain, and what you could not find out.
                - `{AgentModeArguments.MATERIAL_IDS_ARGUMENT}`: the materials worth reading for whoever goes on with your work. Do not copy them into the report.
                """;
    }

    /// <inheritdoc />
    protected override ToolParameterSchemaBuilder Parameters => BuildParameters(AgentReportOutcome.Of(isDeciding: false));

    /// <inheritdoc />
    protected override ToolParameterSchemaBuilder ParametersFor(IAgentRun run) => BuildParameters(OutcomesOf(run));

    private static ToolParameterSchemaBuilder BuildParameters(IReadOnlyList<AgentReportOutcome> outcomes) => ToolParameterSchemaBuilder.Create()
        .RequiredEnum(OUTCOME_ARGUMENT, "How your work ended.", NamesOf(outcomes))
        .RequiredString(SUMMARY_ARGUMENT, $"The result in two or three sentences, at most {MAX_SUMMARY_LENGTH} characters.")
        .RequiredString(REPORT_ARGUMENT, "The whole report, in Markdown.")
        .RequiredStringArray(AgentModeArguments.MATERIAL_IDS_ARGUMENT, "The IDs of the materials worth reading, e.g., m1. Empty when there is none.");

    /// <inheritdoc />
    public override string Icon => AppIcons.TOOL_SUBMIT_REPORT;

    /// <inheritdoc />
    public override IReadOnlySet<string> ContentTraceArgumentNames { get; } = new HashSet<string>(StringComparer.Ordinal) { REPORT_ARGUMENT };

    /// <inheritdoc />
    public override string GetDisplayName() => TB("Submit Report");

    /// <inheritdoc />
    public override string GetDescription() => TB("Lets an agent hand in the report with which its work ends.");

    /// <inheritdoc />
    public override async ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var report = await this.ReadReportAsync(arguments, GetRun(context.ChatThread), token);
        return new([new(TB("The AI wants to hand in its report: {0}"), [ToolCallValue.Of(report.Summary)])]);
    }

    /// <inheritdoc />
    public override async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var run = GetRun(context.ChatThread);
        var report = await this.ReadReportAsync(arguments, run, token);
        await run.SubmitReportAsync(report, token);
        return new()
        {
            JsonContent = new JsonObject
            {
                ["status"] = "submitted",
            },
        };
    }

    private async Task<AgentReport> ReadReportAsync(JsonElement arguments, IAgentRun run, CancellationToken token)
    {
        var outcomes = OutcomesOf(run);
        var outcomeName = ToolArgumentReader.ReadRequiredChoice(arguments, OUTCOME_ARGUMENT, NamesOf(outcomes));
        var outcome = outcomes.First(outcome => outcome.ArgumentName == outcomeName);
        CheckOpenSteps(outcome, run);

        var summary = ToolArgumentReader.ReadRequiredString(arguments, SUMMARY_ARGUMENT);
        if (summary.Length > MAX_SUMMARY_LENGTH)
            throw new ArgumentException($"Argument '{SUMMARY_ARGUMENT}' must be at most {MAX_SUMMARY_LENGTH} characters long, but had {summary.Length}.");

        var text = ToolArgumentReader.ReadRequiredString(arguments, REPORT_ARGUMENT);
        return new(outcome, summary, text, await AgentModeArguments.ReadMaterialIdsAsync(arguments, materialStore, run.SessionKey, token));
    }

    /// <summary>
    /// Checks that whoever hands out the work of a plan does not call it done while some of it is not.
    /// </summary>
    /// <param name="outcome">How the run ends, as its model says.</param>
    /// <param name="run">The run.</param>
    private static void CheckOpenSteps(AgentReportOutcome outcome, IAgentRun run)
    {
        if (outcome is not AgentReportOutcome.DONE || run.Plan is not { } plan || run.GetRolesToDelegateTo().Count is 0)
            return;

        // The review comes only after this report:
        var openSteps = plan.Steps.Where(step => !step.Status.IsSettled && !run.IsReviewer(step.RoleId)).Select(step => step.Id).ToList();
        if (openSteps.Count > 0)
            throw new ArgumentException($"Argument '{OUTCOME_ARGUMENT}' must not be 'done' while these steps of the plan are neither done nor skipped: {string.Join(", ", openSteps)}.");
    }

    private static IReadOnlyList<AgentReportOutcome> OutcomesOf(IAgentRun run) => AgentReportOutcome.Of(run.IsReviewer(run.Role.Id));

    private static string[] NamesOf(IReadOnlyList<AgentReportOutcome> outcomes) => [..outcomes.Select(outcome => outcome.ArgumentName)];
}