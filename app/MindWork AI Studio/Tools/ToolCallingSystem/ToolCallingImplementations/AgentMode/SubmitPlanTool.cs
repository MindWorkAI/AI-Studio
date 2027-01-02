using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Agents.Runtime;
using AIStudio.Agents.Sessions;
using AIStudio.Settings;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Security;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.AgentMode;

/// <summary>
/// Takes the plan for a task, with which the planning of an agent team ends.
/// </summary>
/// <remarks>
/// The user reads and approves the plan, and the team keeps to it. Its texts reach other models later. Therefore, they
/// pass the prompt injection filter here, so that the user approves what these models get.
/// </remarks>
/// <param name="settingsManager">The settings, which say whether the agent team is switched on.</param>
/// <param name="guardService">The filter for prompt injections.</param>
public sealed class SubmitPlanTool(SettingsManager settingsManager, PromptInjectionGuardService guardService) : AgentControlTool(settingsManager)
{
    private const string GOAL_ARGUMENT = "goal";
    private const string STEPS_ARGUMENT = "steps";
    private const string TITLE_PROPERTY = "title";
    private const string INSTRUCTIONS_PROPERTY = "instructions";
    private const string DEPENDS_ON_PROPERTY = "depends_on";
    private const string IS_SEARCH_REQUEST_PROPERTY = "is_search_request";

    private const string STEP_EXPECTATION = $"an object with '{TITLE_PROPERTY}', '{AgentModeArguments.ROLE_ARGUMENT}', '{INSTRUCTIONS_PROPERTY}', '{DEPENDS_ON_PROPERTY}', and '{IS_SEARCH_REQUEST_PROPERTY}'";
    private const string DEPENDS_ON_EXPECTATION = "a list of the numbers of earlier steps such as [1, 2], or an empty list";

    /// <summary>
    /// How many steps a plan may have.
    /// </summary>
    internal const int MAX_STEPS = 30;

    /// <summary>
    /// How long the title of a step may be.
    /// </summary>
    internal const int MAX_TITLE_LENGTH = 120;

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(SubmitPlanTool).Namespace, nameof(SubmitPlanTool));

    /// <inheritdoc />
    protected override string ToolId => ToolSelectionRules.SUBMIT_PLAN_TOOL_ID;

    /// <inheritdoc />
    protected override string DescriptionForModel => "Hand in the plan for the task, which ends your work. The user reads the plan, and the team starts once they approve it.";

    /// <inheritdoc />
    protected override string Instructions => BuildInstructions(string.Empty, string.Empty);

    /// <inheritdoc />
    protected override string InstructionsFor(IAgentRun run)
    {
        var reviewers = run.GetReviewers();
        var reviewRule = reviewers.Count is 0
            ? string.Empty
            : $"""

              - The plan ends with the work of {NamesOf(AgentModeArguments.IdsOf(reviewers))}, one step for each, and none before. Write into its instructions what a good result has to fulfill. It gets the result by itself, so it depends on nothing.
              """;

        var searchers = run.GetSearchers();
        var searchRule = searchers.Count is 0
            ? $"""

              - Nobody in this team can search outside AI Studio right now, so `{IS_SEARCH_REQUEST_PROPERTY}` is false for every step.
              """
            : $"""

              - Set `{IS_SEARCH_REQUEST_PROPERTY}` to true for a step of {NamesOf(AgentModeArguments.IdsOf(searchers))} which looks something up outside AI Studio, such as on the web. Whoever does it gets exactly your instructions and nothing else, neither the task nor the results of other steps. The user approves this text with the plan. So write it in such a way that it stands on its own, and put nothing confidential into it, e.g., no names and no numbers from mails or files. Put public research into steps of its own, which depend on nothing.
              """;

        return BuildInstructions(AgentModeArguments.Describe(run.GetRolesOfSteps()), reviewRule + searchRule);
    }

    private static string BuildInstructions(string roles, string furtherRules) =>
        $"""
        Hand in your plan with `{ToolSelectionRules.SUBMIT_PLAN_TOOL_ID}` once you know enough. This ends your work.
        - `{GOAL_ARGUMENT}` says what the user will have in the end, in their language.
        - AI Studio numbers the steps from 1, in the order in which you name them. Each step is the work of one role:{roles}
        - Write everything a role has to know into the `{INSTRUCTIONS_PROPERTY}` of its step: what to do, with which files, mails, or data, and what the result has to look like. It knows neither the task nor the rest of the plan.
        - `{DEPENDS_ON_PROPERTY}` lists the numbers of the earlier steps whose results a step needs. Steps which do not depend on each other run side by side.
        - Use as few steps as the task needs, at most {MAX_STEPS}. A small task needs a small plan.{furtherRules}
        """;

    /// <inheritdoc />
    protected override ToolParameterSchemaBuilder Parameters => BuildParameters([]);

    /// <inheritdoc />
    protected override ToolParameterSchemaBuilder ParametersFor(IAgentRun run) => BuildParameters(AgentModeArguments.IdsOf(run.GetRolesOfSteps()));

    private static ToolParameterSchemaBuilder BuildParameters(string[] roleIds) => ToolParameterSchemaBuilder.Create()
        .RequiredString(GOAL_ARGUMENT, "What the user will have in the end, in one to three sentences.")
        .RequiredObjectArray(STEPS_ARGUMENT, $"The steps, at most {MAX_STEPS}.", ToolParameterSchemaBuilder.Create()
            .RequiredString(TITLE_PROPERTY, $"What the step is about, in a few words, in the language of the user. At most {MAX_TITLE_LENGTH} characters.")
            .RequiredEnum(AgentModeArguments.ROLE_ARGUMENT, "The role which does the step.", roleIds)
            .RequiredString(INSTRUCTIONS_PROPERTY, "What the role has to do, with everything it has to know.")
            .RequiredIntegerArray(DEPENDS_ON_PROPERTY, "The numbers of the earlier steps whose results this step needs. Empty when it needs none.")
            .RequiredBoolean(IS_SEARCH_REQUEST_PROPERTY, "True when the step looks something up outside AI Studio with nothing but its instructions. False for every other step."));

    /// <inheritdoc />
    public override string Icon => AppIcons.TOOL_SUBMIT_PLAN;

    /// <inheritdoc />
    public override string GetDisplayName() => TB("Submit Plan");

    /// <inheritdoc />
    public override string GetDescription() => TB("Lets an agent hand in the plan for a task, which the user then approves.");

    /// <inheritdoc />
    public override ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var plan = ReadPlan(arguments, GetRun(context.ChatThread));
        return ValueTask.FromResult<ToolCallDescription?>(new([new(TB("The AI wants to hand in a plan with these steps: {0}"), [ToolCallValue.List([..plan.Steps.Select(step => step.Title)])])]));
    }

    /// <inheritdoc />
    public override async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var run = GetRun(context.ChatThread);
        var plan = ReadPlan(arguments, run);
        var source = PromptInjectionSource.ModelAnswer(run.Role.Name);
        var texts = new Queue<string>(await guardService.SanitizeAsync([new(plan.Goal, source), ..plan.Steps.SelectMany(step => new PromptInjectionText[] { new(step.Title, source), new(step.Instructions, source) })], context.PromptInjectionScope));
        plan.Goal = texts.Dequeue();
        foreach (var step in plan.Steps)
        {
            step.Title = texts.Dequeue();
            step.Instructions = texts.Dequeue();
        }

        await run.SubmitPlanAsync(plan, token);
        return new()
        {
            JsonContent = new JsonObject
            {
                ["status"] = "submitted",
                ["step_count"] = plan.Steps.Count,
            },
        };
    }

    private static AgentPlan ReadPlan(JsonElement arguments, IAgentRun run)
    {
        var goal = ToolArgumentReader.ReadRequiredString(arguments, GOAL_ARGUMENT);
        var entries = ToolArgumentReader.ReadRequiredObjects(arguments, STEPS_ARGUMENT, STEP_EXPECTATION);
        if (entries.Count is 0 or > MAX_STEPS)
            throw new ArgumentException($"Argument '{STEPS_ARGUMENT}' must hold 1 to {MAX_STEPS} steps, but held {entries.Count}.");

        List<AgentPlanStep> steps = new(entries.Count);
        foreach (var entry in entries)
        {
            var stepId = steps.Count + 1;
            try
            {
                steps.Add(ReadStep(entry, stepId, run));
            }
            catch (ArgumentException exception)
            {
                throw AgentModeArguments.Within($"Step {stepId}", exception);
            }
        }

        CheckReview(steps, run);
        return new() { Goal = goal, Steps = steps };
    }

    private static AgentPlanStep ReadStep(JsonElement entry, int stepId, IAgentRun run)
    {
        var step = new AgentPlanStep
        {
            Id = stepId,
            Title = ToolArgumentReader.ReadRequiredLine(entry, TITLE_PROPERTY, MAX_TITLE_LENGTH),
            RoleId = AgentModeArguments.ReadRole(entry, run.GetRolesOfSteps()),
            Instructions = ToolArgumentReader.ReadRequiredString(entry, INSTRUCTIONS_PROPERTY),
            DependsOn = ReadDependencies(entry, stepId),
            IsSearchRequest = ToolArgumentReader.ReadRequiredBoolean(entry, IS_SEARCH_REQUEST_PROPERTY),
        };

        if (!step.IsSearchRequest)
            return step;

        if (run.GetSearchers().All(role => role.Role.Id != step.RoleId))
            throw new ArgumentException($"'{IS_SEARCH_REQUEST_PROPERTY}' is true, but the role '{step.RoleId}' cannot search outside AI Studio for others.");

        return step.DependsOn.Count is 0
            ? step
            : throw new ArgumentException($"'{IS_SEARCH_REQUEST_PROPERTY}' is true, so the step gets no results of other steps, but '{DEPENDS_ON_PROPERTY}' names some.");
    }

    private static List<int> ReadDependencies(JsonElement entry, int stepId)
    {
        List<int> dependencies = [];
        foreach (var value in ToolArgumentReader.ReadRequiredValues(entry, DEPENDS_ON_PROPERTY, DEPENDS_ON_EXPECTATION))
        {
            if (value.ValueKind is not JsonValueKind.Number || !value.TryGetInt32(out var number) || number < 1 || number >= stepId)
                throw new ArgumentException($"Every value of '{DEPENDS_ON_PROPERTY}' must be the number of an earlier step, but one was {ToolArgumentReader.Echo(value)}.");

            if (!dependencies.Contains(number))
                dependencies.Add(number);
        }

        return dependencies;
    }

    /// <summary>
    /// Checks that the plan ends with the review, and that no other step is one.
    /// </summary>
    /// <param name="steps">The steps.</param>
    /// <param name="run">The run.</param>
    private static void CheckReview(List<AgentPlanStep> steps, IAgentRun run)
    {
        var reviewers = run.GetReviewers();
        if (reviewers.Count is 0)
            return;

        var reviewerIds = reviewers.Select(role => role.Role.Id).ToHashSet();
        var work = steps.SkipLast(reviewers.Count).ToList();
        var end = steps.TakeLast(reviewers.Count).Select(step => step.RoleId);
        if (work.Count is 0 || !reviewerIds.SetEquals(end) || work.Any(step => reviewerIds.Contains(step.RoleId)))
            throw new ArgumentException($"The plan must end with the work of {NamesOf(AgentModeArguments.IdsOf(reviewers))}, one step for each, after at least one step of another role, and no earlier step may belong to them.");
    }

    private static string NamesOf(IEnumerable<string> roleIds) => string.Join(" and ", roleIds.Select(roleId => $"`{roleId}`"));
}