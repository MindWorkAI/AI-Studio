using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Agents.Runtime;
using AIStudio.Agents.Sessions;
using AIStudio.Settings;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.AgentMode;

/// <summary>
/// Lets whoever hands out the work of a plan say which of its steps are done.
/// </summary>
/// <remarks>
/// The user follows the work by these steps. That somebody works on one, AI Studio says itself.
/// </remarks>
/// <param name="settingsManager">The settings, which say whether the agent team is switched on.</param>
public sealed class UpdatePlanStepTool(SettingsManager settingsManager) : AgentControlTool(settingsManager)
{
    private const string STATUS_ARGUMENT = "status";
    private const string REASON_ARGUMENT = "reason";

    /// <summary>
    /// How long the reason may be.
    /// </summary>
    private const int MAX_REASON_LENGTH = 500;

    private static readonly AgentPlanStepStatus[] STATUSES = [AgentPlanStepStatus.DONE, AgentPlanStepStatus.SKIPPED, AgentPlanStepStatus.OPEN];

    private static readonly string[] STATUS_NAMES = [..STATUSES.Select(status => status.ArgumentName)];

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(UpdatePlanStepTool).Namespace, nameof(UpdatePlanStepTool));

    /// <inheritdoc />
    protected override string ToolId => ToolSelectionRules.UPDATE_PLAN_STEP_TOOL_ID;

    /// <inheritdoc />
    protected override string DescriptionForModel => "Say that a step of the plan is done, is left out, or has to be done again. The user follows the work by these steps.";

    /// <inheritdoc />
    protected override string Instructions =>
        $"""
        Keep the plan up to date with `{ToolSelectionRules.UPDATE_PLAN_STEP_TOOL_ID}`, as soon as you have read a report.
        - `done`: the report brought what the step is for. Only then, or once it is skipped, the steps which depend on it can start.
        - `skipped`: the step is not needed anymore, or nobody can do it. `{REASON_ARGUMENT}` says why, and the user reads it, so write it in their language.
        - `open`: the step has to be done again. Handing out its work once more with `{ToolSelectionRules.DELEGATE_TASKS_TOOL_ID}` does this by itself.
        - AI Studio marks the step of the review itself, and no step can be done before you handed it out.
        """;

    /// <inheritdoc />
    protected override ToolParameterSchemaBuilder Parameters => ToolParameterSchemaBuilder.Create()
        .RequiredInteger(AgentModeArguments.STEP_ID_ARGUMENT, "The number of the step of the plan.")
        .RequiredEnum(STATUS_ARGUMENT, "The new status.", STATUS_NAMES)
        .RequiredString(REASON_ARGUMENT, $"Why, in one sentence of at most {MAX_REASON_LENGTH} characters. Needed for skipped; otherwise, it may be empty.");

    /// <inheritdoc />
    public override string Icon => AppIcons.TOOL_UPDATE_PLAN_STEP;

    /// <inheritdoc />
    public override string GetDisplayName() => TB("Update Plan");

    /// <inheritdoc />
    public override string GetDescription() => TB("Lets an agent mark the steps of the plan which are done or left out.");

    /// <inheritdoc />
    public override ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var update = ReadUpdate(arguments, GetRun(context.ChatThread));
        var template = update.Status switch
        {
            AgentPlanStepStatus.DONE => TB("The AI wants to mark the step '{0}' of the plan as done."),
            AgentPlanStepStatus.SKIPPED => TB("The AI wants to leave out the step '{0}' of the plan."),

            _ => TB("The AI wants to have the step '{0}' of the plan done again."),
        };

        return ValueTask.FromResult<ToolCallDescription?>(new([new(template, [ToolCallValue.Of(update.Step.Title)])]));
    }

    /// <inheritdoc />
    public override async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var run = GetRun(context.ChatThread);
        var update = ReadUpdate(arguments, run);
        await run.UpdatePlanStepAsync(update.Step.Id, update.Status, update.Reason, token);

        var unsettledSteps = run.Plan!.Steps.Where(step => !step.Status.IsSettled && !run.IsReviewer(step.RoleId)).Select(step => JsonValue.Create(step.Id));
        return new()
        {
            JsonContent = new JsonObject
            {
                [AgentModeArguments.STEP_ID_ARGUMENT] = update.Step.Id,
                [STATUS_ARGUMENT] = update.Status.ArgumentName,
                ["remaining_step_ids"] = new JsonArray([..unsettledSteps]),
            },
        };
    }

    private static PlanStepUpdate ReadUpdate(JsonElement arguments, IAgentRun run)
    {
        var step = AgentModeArguments.ReadStep(arguments, run.Plan);
        if (run.IsReviewer(step.RoleId))
            throw new ArgumentException($"Argument '{AgentModeArguments.STEP_ID_ARGUMENT}' names step {step.Id}, which is the review. AI Studio sets its status itself, and nobody can leave it out.");

        var statusName = ToolArgumentReader.ReadRequiredChoice(arguments, STATUS_ARGUMENT, STATUS_NAMES);
        var status = STATUSES.First(status => status.ArgumentName == statusName);
        if (!step.Status.MayBecome(status))
            throw new ArgumentException($"Step {step.Id} is '{step.Status.ArgumentName}', and from there it cannot become '{statusName}'.");

        var reason = ToolArgumentReader.ReadRequiredText(arguments, REASON_ARGUMENT).Trim();
        if (reason.Length > MAX_REASON_LENGTH)
            throw new ArgumentException($"Argument '{REASON_ARGUMENT}' must be at most {MAX_REASON_LENGTH} characters long, but had {reason.Length}.");

        return status is AgentPlanStepStatus.SKIPPED && reason.Length is 0
            ? throw new ArgumentException($"Argument '{REASON_ARGUMENT}' must say why the step is left out, but was empty.")
            : new(step, status, reason);
    }
}