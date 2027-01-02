using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

using AIStudio.Agents.Harnesses;
using AIStudio.Agents.Runtime;
using AIStudio.Tests.Agents.Runtime;
using AIStudio.Tools.ToolCallingSystem;

using SharedTools.Text;

namespace AIStudio.Tests.Agents.Harnesses;

/// <summary>
/// Checks the agent teams which come with the app, and holds what each of their roles may do.
/// </summary>
/// <remarks>
/// The snapshot states nothing about what is right. It shows in every review when a role gets a tool, a right, or a
/// higher limit. When a difference appears, read it first. If every line of it is wanted, delete the snapshot, run the
/// test once to write it anew, and commit the new file together with the change that caused it.
/// </remarks>
[TestFixture]
public sealed class TeamsOfTheAppTests
{
    private static readonly string DIRECTORY = ResolveDirectory();

    private static readonly string FILE_PATH = Path.Combine(DIRECTORY, "AgentTeamSnapshot.txt");

    private static readonly string ACTUAL_FILE_PATH = Path.Combine(DIRECTORY, "AgentTeamSnapshot.actual.txt");

    /// <summary>
    /// Every team written in C#, whether Program.cs registers it or not.
    /// </summary>
    private static IReadOnlyList<AgentHarnessDefinition> Teams { get; } =
    [
        ..typeof(IAgentHarness).Assembly.GetTypes()
            .Where(type => type.IsAssignableTo(typeof(IAgentHarness)) && type is { IsAbstract: false })
            .Select(type => ((IAgentHarness)Activator.CreateInstance(type)!).GetDefinition())
            .OrderBy(team => team.Id.Value, StringComparer.Ordinal),
    ];

    private static AgentHarnessDefinition BusinessTeam => Teams.Single(team => team.Id == AgentHarnessId.BUSINESS_TEAM);

    [Test]
    public void EveryTeamIsSound()
    {
        Assert.That(Teams, Is.Not.Empty);
        Assert.That(Teams.SelectMany(AgentHarnessValidator.Validate).Select(issue => issue.Description), Is.Empty);
    }

    [Test]
    public async Task TheRolesMayDoWhatTheSnapshotRecorded()
    {
        var recorded = File.Exists(FILE_PATH) ? (await File.ReadAllTextAsync(FILE_PATH)).ReplaceLineEndings("\n") : null;
        var current = Render();

        if (recorded is null)
        {
            await File.WriteAllTextAsync(FILE_PATH, current);
            Assert.Fail($"There was no snapshot yet, so one was written to {FILE_PATH}. Read it and commit it, then this test turns green.");
            return;
        }

        if (recorded == current)
        {
            File.Delete(ACTUAL_FILE_PATH);
            return;
        }

        await File.WriteAllTextAsync(ACTUAL_FILE_PATH, current);
        Assert.Fail($"The teams of the app changed. Compare {FILE_PATH} with {ACTUAL_FILE_PATH}.");
    }

    /// <summary>
    /// The user has approved nothing by then, neither a search nor a change.
    /// </summary>
    [Test]
    public void WhoeverPlansOnlyReads()
    {
        var planners = Teams.SelectMany(team => team.Roles).Where(role => role.ControlToolIds.Contains(ToolSelectionRules.SUBMIT_PLAN_TOOL_ID));

        Assert.That(planners.Select(role => AgentToolCatalog.RightsOf(role.ToolIds) & ~AgentToolRights.READS_PRIVATE_CONTENT), Has.All.EqualTo(AgentToolRights.NONE));
    }

    /// <summary>
    /// Once a mail was read, nothing may go out anymore. So a role with both would lose its web search by chance.
    /// </summary>
    [Test]
    public void NobodyReadsMailsAndSearchesTheWeb()
    {
        var mailReaders = Teams.SelectMany(team => team.Roles).Where(role => role.ToolIds.Contains(ToolSelectionRules.SEARCH_MAILS_TOOL_ID));

        Assert.That(mailReaders.Where(role => AgentToolCatalog.RightsOf(role.ToolIds).HasFlag(AgentToolRights.SEARCHES_THE_WEB)).Select(role => role.Id), Is.Empty);
    }

    [Test]
    public void APromptNamesOnlyToolsTheRoleHas()
    {
        var toolIds = AgentToolCatalog.RIGHTS_BY_TOOL_ID.Keys.Concat(AgentControlTools.TOOL_IDS).ToList();
        var unknownTools = Teams.SelectMany(team => team.Roles).SelectMany(role => toolIds.Where(toolId => role.SystemPrompt.Contains($"`{toolId}`")).Except([..role.ToolIds, ..role.ControlToolIds]).Select(toolId => $"{role.Id}: {toolId}"));

        Assert.That(unknownTools, Is.Empty);
    }

    [Test]
    public void TheBusinessTeamKnowsWhoDoesWhat()
    {
        var run = new TestAgentRun { RoleId = "coordination", Team = WithTools(_ => true) };
        using (Assert.EnterMultipleScope())
        {
            Assert.That(IdsOf(run.GetRolesOfSteps()), Is.EqualTo(new[] { "research", "calculation", "analysis", "processing", "writing", "review" }));
            Assert.That(IdsOf(run.GetRolesToDelegateTo()), Is.EqualTo(new[] { "research", "calculation", "analysis", "processing", "writing" }));
            Assert.That(IdsOf(run.GetReviewers()), Is.EqualTo(new[] { "review" }));
            Assert.That(IdsOf(run.GetSearchers()), Is.EqualTo(new[] { "research" }));
        }
    }

    private static IEnumerable<TestCaseData> SwitchedOffTools()
    {
        string[] computing = [ToolSelectionRules.CALCULATE_TOOL_ID, ToolSelectionRules.COMPUTE_SYMBOLICALLY_TOOL_ID, ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID, ToolSelectionRules.LOOK_UP_FORMULA_TOOL_ID];
        string[] business = [ToolSelectionRules.FINANCIAL_MATHEMATICS_TOOL_ID, ToolSelectionRules.AMORTIZATION_SCHEDULE_TOOL_ID, ToolSelectionRules.DEPRECIATION_SCHEDULE_TOOL_ID];

        yield return Without("mathematics", computing, []);
        yield return Without("all computing", [..computing, ..business], ["calculation"]);
        yield return Without("mailboxes", [ToolSelectionRules.SEARCH_MAILS_TOOL_ID, ToolSelectionRules.READ_MAIL_TOOL_ID, ToolSelectionRules.CHECK_MAIL_TRUST_TOOL_ID, ToolSelectionRules.COUNT_MAILS_TOOL_ID, ToolSelectionRules.LIST_MAIL_FOLDERS_TOOL_ID], ["processing"]);
        yield return Without("the web", [ToolSelectionRules.WEB_SEARCH_TOOL_ID, ToolSelectionRules.READ_WEB_PAGE_TOOL_ID], []);
        yield return Without("everything", [..AgentToolCatalog.RIGHTS_BY_TOOL_ID.Keys], ["research", "calculation", "processing"]);
    }

    /// <summary>
    /// Writing, judging, and checking a text takes no tool, so the team always has something it can do.
    /// </summary>
    [TestCaseSource(nameof(SwitchedOffTools))]
    public void TheBusinessTeamWorksWithoutTheRolesWhoseToolsAreMissing(string[] missingToolIds, string[] missingRoleIds)
    {
        var readiness = WithTools(toolId => !missingToolIds.Contains(toolId));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(readiness.CanWork, Is.True);
            Assert.That(IdsOf(readiness.Roles.Where(role => !role.CanWork)), Is.EquivalentTo(missingRoleIds));
        }
    }

    private static TestCaseData Without(string name, string[] missingToolIds, string[] missingRoleIds) => new TestCaseData(missingToolIds, missingRoleIds).SetArgDisplayNames($"without {name}");

    private static AgentTeamReadiness WithTools(Func<string, bool> isAvailable) => AgentTeamReadiness.Of(BusinessTeam, areToolsEnabled: true, AgentToolCatalog.RIGHTS_BY_TOOL_ID.Keys.Where(isAvailable).ToHashSet(StringComparer.Ordinal));

    private static IEnumerable<string> IdsOf(IEnumerable<AgentRoleReadiness> roles) => roles.Select(role => role.Role.Id.Value);

    private static string Render()
    {
        var text = new StringBuilder();
        foreach (var team in Teams)
        {
            text.AppendLineLF($"# {team.Id}");
            foreach (var role in team.Roles)
            {
                text.AppendLineLF();
                text.AppendLineLF($"## {role.Id}");
                text.AppendLineLF($"purpose: {role.Purpose}");
                text.AppendLineLF($"rights: {AgentToolCatalog.RightsOf(role.ToolIds)}");
                text.AppendLineLF($"limits: {Shown(role.Limits.MaximumToolCalls)} tool calls, {Shown(role.Limits.MaximumToolResultCharacters)} characters of results, {(role.Limits.MaximumTokens is { } tokens ? Shown(tokens) : "any number of")} tokens");
                text.AppendLineLF($"control tools: {string.Join(", ", role.ControlToolIds)}");
                text.AppendLineLF($"works only with one of: {(role.RequiresAnyOf.Count > 0 ? string.Join(", ", role.RequiresAnyOf) : "no tool needed")}");
                text.AppendLineLF(role.ToolIds.Count > 0 ? "tools:" : "tools: none");
                foreach (var toolId in role.ToolIds)
                    text.AppendLineLF($"- {toolId}: {AgentToolCatalog.RightsOf([toolId])}");
            }

            text.AppendLineLF();
            text.AppendLineLF("## Flow");
            foreach (var station in team.Flow.Stations)
                text.AppendLineLF($"- {station.Id}: {station.Kind}{(station.IsRequired ? ", required" : string.Empty)}{(station.RoleIds.Count > 0 ? $", {string.Join(" + ", station.RoleIds)}" : string.Empty)}");

            foreach (var handover in team.Flow.Handovers)
                text.AppendLineLF($"- {handover.From} -> {handover.To}: {handover.Kind}, {handover.Outcome}{(handover.MaximumTimes is { } times ? $", at most {Shown(times)} times" : string.Empty)}");
        }

        return text.ToString().TrimEnd('\n');
    }

    private static string Shown(long number) => number.ToString("N0", CultureInfo.InvariantCulture);

    private static string ResolveDirectory([CallerFilePath] string sourceFilePath = "") => Path.GetDirectoryName(sourceFilePath)!;
}