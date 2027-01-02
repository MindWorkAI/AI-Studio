using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Agents.Harnesses;
using AIStudio.Agents.Runtime;
using AIStudio.Agents.Sessions;
using AIStudio.Chat;
using AIStudio.Settings;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.RAG;
using AIStudio.Tools.Security;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.AgentMode;

/// <summary>
/// Hands out work of the plan to other roles of an agent team, and returns their reports.
/// </summary>
/// <remarks>
/// The call lasts as long as the work does, without any limit of its own: the budget of the session limits it.<br/><br/>
///
/// A model gets the beginning of each report, and reads the rest with read_material. The run takes over what the reports
/// demand, as if it had read all of them. One which its provider may not see comes without its content.
/// </remarks>
/// <param name="settingsManager">The settings, which say whether the agent team is switched on.</param>
/// <param name="materialStore">The materials of the sessions, among them the reports.</param>
/// <param name="guardService">The filter for prompt injections.</param>
public sealed class DelegateTasksTool(SettingsManager settingsManager, AgentMaterialStore materialStore, PromptInjectionGuardService guardService) : AgentControlTool(settingsManager)
{
    private const string TASKS_ARGUMENT = "tasks";
    private const string TITLE_PROPERTY = "title";
    private const string INSTRUCTIONS_PROPERTY = "instructions";
    private const string IS_SEARCH_REQUEST_PROPERTY = "is_search_request";

    private const string TASK_EXPECTATION = $"an object with '{AgentModeArguments.STEP_ID_ARGUMENT}', '{AgentModeArguments.ROLE_ARGUMENT}', '{TITLE_PROPERTY}', '{INSTRUCTIONS_PROPERTY}', '{AgentModeArguments.MATERIAL_IDS_ARGUMENT}', and '{IS_SEARCH_REQUEST_PROPERTY}'";

    /// <summary>
    /// How many tasks a call may hand out.
    /// </summary>
    internal const int MAX_TASKS = 10;

    /// <summary>
    /// How many characters of a report the model gets at most.
    /// </summary>
    internal const int MAX_SHOWN_REPORT_LENGTH = 6_000;

    /// <summary>
    /// How many characters of all reports together the model gets at most.
    /// </summary>
    internal const int MAX_SHOWN_REPORTS_LENGTH = 20_000;

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(DelegateTasksTool).Namespace, nameof(DelegateTasksTool));

    /// <inheritdoc />
    protected override string ToolId => ToolSelectionRules.DELEGATE_TASKS_TOOL_ID;

    /// <inheritdoc />
    protected override string DescriptionForModel => "Hand out work of the plan to other roles of the team. Returns their reports once all of these tasks are done.";

    /// <inheritdoc />
    protected override string Instructions => BuildInstructions(string.Empty, string.Empty);

    /// <inheritdoc />
    protected override string InstructionsFor(IAgentRun run)
    {
        var searchers = GetSearchers(run);
        var searchRules = searchers.Length is 0
            ? string.Empty
            : $"""

              - Whoever gets a task from you takes over what you have read so far. Once that was something internal, such as a report on mails or files, `{searchers[0]}` cannot search outside AI Studio for you anymore. So hand out public research first, or in the same call as the work with internal content.
              - `{IS_SEARCH_REQUEST_PROPERTY}` avoids this: the role then gets exactly the `{INSTRUCTIONS_PROPERTY}` and nothing else, so `{AgentModeArguments.MATERIAL_IDS_ARGUMENT}` has to be empty. Set it to true for the steps which the plan marks as search requests, and leave their `{INSTRUCTIONS_PROPERTY}` empty. The user may have to approve any other text before, so ask only for what you really need, and put nothing confidential into it.
              """;

        return BuildInstructions(AgentModeArguments.Describe(run.GetRolesToDelegateTo()), searchRules);
    }

    private static string BuildInstructions(string roles, string searchRules) =>
        $"""
        Hand out the work with `{ToolSelectionRules.DELEGATE_TASKS_TOOL_ID}`. It returns once all tasks of the call are done, with one report for each.
        - Put tasks which do not depend on each other into one call, at most {MAX_TASKS}, so that they run side by side. A step can start once every step it depends on is done or skipped.
        - These roles take work from you:{roles}
        - Leave `{INSTRUCTIONS_PROPERTY}` empty to use those of the step. Write your own when the role needs more than that, or has to do something again. It learns nothing but these instructions and the materials in `{AgentModeArguments.MATERIAL_IDS_ARGUMENT}`, so name there the reports it needs instead of repeating them.
        - When `report_is_complete` is false, you have only the beginning. Read the rest with `{ToolSelectionRules.READ_MATERIAL_TOOL_ID}` and the `report_id`, as far as you need it.{searchRules}
        """;

    /// <inheritdoc />
    protected override ToolParameterSchemaBuilder Parameters => BuildParameters([]);

    /// <inheritdoc />
    protected override ToolParameterSchemaBuilder ParametersFor(IAgentRun run) => BuildParameters(AgentModeArguments.IdsOf(run.GetRolesToDelegateTo()));

    private static ToolParameterSchemaBuilder BuildParameters(string[] roleIds) => ToolParameterSchemaBuilder.Create()
        .RequiredObjectArray(TASKS_ARGUMENT, $"The tasks, at most {MAX_TASKS}, which run side by side.", ToolParameterSchemaBuilder.Create()
            .RequiredInteger(AgentModeArguments.STEP_ID_ARGUMENT, "The number of the step of the plan which the task belongs to.")
            .RequiredEnum(AgentModeArguments.ROLE_ARGUMENT, "The role which does the task, usually the one of the step.", roleIds)
            .RequiredString(TITLE_PROPERTY, $"What the task is about, in a few words, in the language of the user. At most {SubmitPlanTool.MAX_TITLE_LENGTH} characters.")
            .RequiredString(INSTRUCTIONS_PROPERTY, "What the role has to do, with everything it has to know. Empty to use the instructions of the step.")
            .RequiredStringArray(AgentModeArguments.MATERIAL_IDS_ARGUMENT, "The IDs of the materials the role is to read, e.g., m1. Empty when it needs none.")
            .RequiredBoolean(IS_SEARCH_REQUEST_PROPERTY, "True when the role is to search outside AI Studio with nothing but the instructions. False for every other task."));

    /// <inheritdoc />
    public override string Icon => AppIcons.TOOL_DELEGATE_TASKS;

    /// <inheritdoc />
    public override ToolResultFiltering ResultFiltering => ToolResultFiltering.BY_TOOL;

    /// <inheritdoc />
    public override string GetDisplayName() => TB("Delegate Tasks");

    /// <inheritdoc />
    public override string GetDescription() => TB("Lets an agent hand out work to the other agents of its team, and read their reports.");

    /// <inheritdoc />
    public override async ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var delegations = await this.ReadDelegationsAsync(arguments, GetRun(context.ChatThread), token);
        return new([new(TB("The AI wants to hand out these tasks to other agents: {0}"), [ToolCallValue.List([..delegations.Select(delegation => delegation.Title)])])]);
    }

    /// <inheritdoc />
    public override async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var run = GetRun(context.ChatThread);
        var delegations = await this.ReadDelegationsAsync(arguments, run, token);

        // What the model wrote goes to other models from here on:
        var writer = PromptInjectionSource.ModelAnswer(run.Role.Name);
        var texts = new Queue<string>(await guardService.SanitizeAsync([..delegations.SelectMany(delegation => new PromptInjectionText[] { new(delegation.Title, writer), new(delegation.Instructions, writer) })], context.PromptInjectionScope));
        List<AgentDelegation> filteredDelegations = [];
        foreach (var delegation in delegations)
            filteredDelegations.Add(delegation with { Title = texts.Dequeue(), Instructions = texts.Dequeue() });

        var results = await run.DelegateAsync(filteredDelegations, token);
        return await this.BuildResultAsync(run, results, context, token);
    }

    private async Task<ToolExecutionResult> BuildResultAsync(IAgentRun run, IReadOnlyList<AgentDelegationResult> results, ToolExecutionContext context, CancellationToken token)
    {
        var shownLength = Math.Min(MAX_SHOWN_REPORT_LENGTH, MAX_SHOWN_REPORTS_LENGTH / Math.Max(1, results.Count));
        var restrictions = ChatRestrictions.NONE;
        List<Source> sources = [];
        List<SourcePassage> passages = [];
        HashSet<string> webAddresses = new(StringComparer.Ordinal);
        var reports = new JsonArray();
        foreach (var result in results)
        {
            var report = new JsonObject
            {
                [AgentModeArguments.STEP_ID_ARGUMENT] = result.Delegation.StepId,
                [AgentModeArguments.ROLE_ARGUMENT] = result.Delegation.RoleId.Value,
                [TITLE_PROPERTY] = result.Delegation.Title,
                ["outcome"] = result.Outcome.ArgumentName,
            };

            reports.Add(report);
            var material = result.ReportId is null ? null : await materialStore.TryFindAsync(run.SessionKey, result.ReportId, token);
            var page = material is null ? null : await materialStore.TryReadPageAsync(run.SessionKey, material, 1, token);
            if (material is null || page is null)
            {
                report["reason"] = result.Reason is { Length: > 0 } reason ? reason : "The report cannot be read.";
                continue;
            }

            report["report_id"] = material.Id;
            if (!material.Restrictions.IsLLMProviderAllowed(context.Provider))
            {
                report["reason"] = "The report holds content which your AI provider may not see. Other roles may be able to read it.";
                continue;
            }

            var roleName = run.TeamRoles.FirstOrDefault(role => role.Role.Id == result.Delegation.RoleId)?.Role.Name ?? result.Delegation.RoleId.Value;
            var source = PromptInjectionSource.ModelAnswer(roleName);
            var filtered = await guardService.SanitizeAsync([new(material.Summary, source), new(page.Text, source)], context.PromptInjectionScope);
            var shownText = filtered[1].Shorten(shownLength);
            report["summary"] = filtered[0];
            report["report"] = shownText;
            report["report_is_complete"] = !page.HasMore && filtered[1].Length <= shownLength;
            report[AgentModeArguments.MATERIAL_IDS_ARGUMENT] = new JsonArray([..result.MaterialIds.Select(id => JsonValue.Create(id))]);

            restrictions = restrictions.StricterOf(material.Restrictions);
            sources.AddRange(material.Sources);
            passages.AddRange(page.Passages.Where(passage => shownText.Contains(passage.Text, StringComparison.Ordinal)));
            webAddresses.UnionWith(material.WebAddressesFromTools);
        }

        return new()
        {
            JsonContent = new JsonObject
            {
                ["reports"] = reports,
            },
            Sources = sources,
            Passages = passages,
            RequiredProviderConfidence = restrictions.ProviderConfidence,
            RequiredDataSecurity = restrictions.DataSecurity,
            RequiredOutboundDataRestriction = restrictions.OutboundData,

            // As in ReadMaterialTool: the models wrote the reports, and may have put anything into an address.
            WebAddressesCountAsGiven = false,
            WebAddressesFromTools = webAddresses,
        };
    }

    private async Task<IReadOnlyList<AgentDelegation>> ReadDelegationsAsync(JsonElement arguments, IAgentRun run, CancellationToken token)
    {
        var entries = ToolArgumentReader.ReadRequiredObjects(arguments, TASKS_ARGUMENT, TASK_EXPECTATION);
        if (entries.Count is 0 or > MAX_TASKS)
            throw new ArgumentException($"Argument '{TASKS_ARGUMENT}' must hold 1 to {MAX_TASKS} tasks, but held {entries.Count}.");

        List<AgentDelegation> delegations = new(entries.Count);
        foreach (var entry in entries)
        {
            try
            {
                delegations.Add(await this.ReadDelegationAsync(entry, run, token));
            }
            catch (ArgumentException exception)
            {
                throw AgentModeArguments.Within($"Task {delegations.Count + 1}", exception);
            }
        }

        return delegations;
    }

    private async Task<AgentDelegation> ReadDelegationAsync(JsonElement entry, IAgentRun run, CancellationToken token)
    {
        var step = AgentModeArguments.ReadStep(entry, run.Plan);
        if (run.IsReviewer(step.RoleId))
            throw new ArgumentException($"Step {step.Id} is the review, which AI Studio starts itself once you have handed in your report.");

        var unsettledIds = run.Plan!.Steps.Where(other => step.DependsOn.Contains(other.Id) && !other.Status.IsSettled).Select(other => other.Id).ToList();
        if (unsettledIds.Count > 0)
            throw new ArgumentException($"Step {step.Id} depends on steps which are neither done nor skipped: {string.Join(", ", unsettledIds)}.");

        var roleId = AgentModeArguments.ReadRole(entry, run.GetRolesToDelegateTo());
        var title = ToolArgumentReader.ReadRequiredLine(entry, TITLE_PROPERTY, SubmitPlanTool.MAX_TITLE_LENGTH);
        var instructions = ToolArgumentReader.ReadRequiredText(entry, INSTRUCTIONS_PROPERTY).Trim();
        var materialIds = await AgentModeArguments.ReadMaterialIdsAsync(entry, materialStore, run.SessionKey, token);
        var isSearchRequest = ToolArgumentReader.ReadRequiredBoolean(entry, IS_SEARCH_REQUEST_PROPERTY);

        var isTextOfThePlan = instructions.Length is 0 || instructions == step.Instructions;
        if (step.IsSearchRequest && isTextOfThePlan && !isSearchRequest)
            throw new ArgumentException($"The plan marks step {step.Id} as a search request, but '{IS_SEARCH_REQUEST_PROPERTY}' is false.");

        if (isSearchRequest && !GetSearchers(run).Contains(roleId))
            throw new ArgumentException($"'{IS_SEARCH_REQUEST_PROPERTY}' is true, but the role '{roleId}' cannot search outside AI Studio for others.");

        if (isSearchRequest && materialIds.Count > 0)
            throw new ArgumentException($"'{IS_SEARCH_REQUEST_PROPERTY}' is true, so the role gets nothing but the instructions, but '{AgentModeArguments.MATERIAL_IDS_ARGUMENT}' names some materials.");

        return new(step.Id, roleId, title, isTextOfThePlan ? step.Instructions : instructions, materialIds)
        {
            IsSearchRequest = isSearchRequest,
            IsApprovedWithPlan = step.IsSearchRequest && isTextOfThePlan && roleId == step.RoleId,
        };
    }

    /// <summary>
    /// The IDs of the roles which take work from the run and can search outside AI Studio.
    /// </summary>
    private static AgentRoleId[] GetSearchers(IAgentRun run) => [..run.GetSearchers().Select(role => role.Role.Id).Intersect(run.GetRolesToDelegateTo().Select(role => role.Role.Id))];
}