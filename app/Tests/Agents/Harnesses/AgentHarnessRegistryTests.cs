using AIStudio.Agents.Harnesses;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.Extensions.Logging.Abstractions;

using static AIStudio.Tests.Agents.Harnesses.TestTeams;

namespace AIStudio.Tests.Agents.Harnesses;

/// <summary>
/// Checks which agent teams anybody can choose.
/// </summary>
[TestFixture]
public sealed class AgentHarnessRegistryTests
{
    private sealed class Harness(Func<AgentHarnessDefinition> definition) : IAgentHarness
    {
        public AgentHarnessDefinition GetDefinition() => definition();
    }

    private sealed class PluginSource(params IAgentHarness[] harnesses) : IAgentHarnessSource
    {
        public IReadOnlyList<IAgentHarness> Harnesses { get; set; } = harnesses;

        public string SourceName => "plugins";

        public IReadOnlyList<IAgentHarness> GetHarnesses() => this.Harnesses;
    }

    private sealed class BrokenSource : IAgentHarnessSource
    {
        public string SourceName => "broken";

        public IReadOnlyList<IAgentHarness> GetHarnesses() => throw new InvalidOperationException("No team today.");
    }

    private static IEnumerable<TestCaseData> BrokenTeams()
    {
        yield return Broken(AgentHarnessIssueKind.INVALID_HARNESS_ID, With(SingleRoleTeam(), id: new("A.Team")));
        yield return Broken(AgentHarnessIssueKind.MISSING_NAME, With(SingleRoleTeam(), name: " "));
        yield return Broken(AgentHarnessIssueKind.NO_ROLE, Team(new() { Stations = [Task(), Result()], Handovers = [Next(TASK, RESULT)] }));
        yield return Broken(AgentHarnessIssueKind.INVALID_ROLE_ID, TeamWith(Role("Solo")));
        yield return Broken(AgentHarnessIssueKind.DUPLICATE_ROLE_ID, TeamWith(Role("solo"), Role("solo")));
        yield return Broken(AgentHarnessIssueKind.INCOMPLETE_ROLE, TeamWith(new AgentRoleDefinition { Id = new("solo"), Name = "Solo", Description = "Alone.", Icon = "icon", Purpose = "Alone.", SystemPrompt = string.Empty, Limits = new(1, 1, null) }));
        yield return Broken(AgentHarnessIssueKind.TOOL_NOT_FOR_AGENTS, TeamWith(Role("solo", [ToolSelectionRules.DELETE_MAILS_TOOL_ID])));
        yield return Broken(AgentHarnessIssueKind.REQUIRED_TOOL_MISSING, TeamWith(Role("solo", [ToolSelectionRules.CALCULATE_TOOL_ID], [ToolSelectionRules.WEB_SEARCH_TOOL_ID])));
        yield return Broken(AgentHarnessIssueKind.INVALID_LIMIT, TeamWith(new AgentRoleDefinition { Id = new("solo"), Name = "Solo", Description = "Alone.", Icon = "icon", Purpose = "Alone.", SystemPrompt = "Alone.", Limits = new(1, 1, 0) }));
        yield return Broken(AgentHarnessIssueKind.UNKNOWN_CONTROL_TOOL, TeamWith(Role("solo", controlToolIds: [ToolSelectionRules.SUBMIT_REPORT_TOOL_ID, ToolSelectionRules.READ_FILE_TOOL_ID])));
        yield return Broken(AgentHarnessIssueKind.NO_ENDING_TOOL, TeamWith(Role("solo", controlToolIds: ToolSelectionRules.READ_MATERIAL_TOOL_ID)));
        yield return Broken(AgentHarnessIssueKind.DELEGATION_TOOL_MISSING, Team(FullFlow(), [..FullTeam().Roles.Select(role => role.Id.Value is "lead" ? Role("lead") : role)]));
        yield return Broken(AgentHarnessIssueKind.DELEGATION_TOOL_UNUSED, TeamWith(Role("solo", controlToolIds: [ToolSelectionRules.SUBMIT_REPORT_TOOL_ID, ToolSelectionRules.DELEGATE_TASKS_TOOL_ID])));
        yield return Broken(AgentHarnessIssueKind.NO_RESULT, Team(new() { Stations = [Task(), Station("solo")], Handovers = [Next(TASK, "solo")] }, Role("solo")));
    }

    [TestCaseSource(nameof(BrokenTeams))]
    public void ATeamWhichIsNotSoundIsLeftOut(AgentHarnessIssueKind expectedKind, AgentHarnessDefinition definition)
    {
        var registry = CreateRegistry(new PluginSource(new Harness(() => definition), new Harness(FullTeam)));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(AgentHarnessValidator.Validate(definition).Select(issue => issue.Kind), Does.Contain(expectedKind));
            Assert.That(registry.GetDefinitions().Select(team => team.Name), Is.EqualTo(new[] { "Test team" }), "The sound team next to it stays.");
            Assert.That(registry.Find(TEST_TEAM)!.Roles, Has.Count.EqualTo(5));
        }
    }

    [Test]
    public void EveryRuleForATeamHasATest()
    {
        var tested = BrokenTeams().Select(testCase => (AgentHarnessIssueKind)testCase.Arguments[0]!).Where(kind => kind < AgentHarnessIssueKind.NOT_EXACTLY_ONE_TASK);

        Assert.That(tested, Is.EquivalentTo(Enum.GetValues<AgentHarnessIssueKind>().Where(kind => kind < AgentHarnessIssueKind.NOT_EXACTLY_ONE_TASK)));
    }

    [Test]
    public void NoRoleGetsAWholeCollection()
    {
        Assert.That(AgentHarnessValidator.Validate(TeamWith(Role("solo", [ToolSelectionRules.MAILBOX_CHANGES_COLLECTION_ID]))), Is.EqualTo(new[] { new AgentHarnessIssue(AgentHarnessIssueKind.TOOL_NOT_FOR_AGENTS, ToolSelectionRules.MAILBOX_CHANGES_COLLECTION_ID) }));
    }

    /// <summary>
    /// A plan says nothing about whether a result is good, so the work would never get on.
    /// </summary>
    [Test]
    public void ARoleWhichDecidesHasToReport()
    {
        var team = Team(FullFlow(), [..FullTeam().Roles.Select(role => role.Id.Value is "review" ? Role("review", controlToolIds: ToolSelectionRules.SUBMIT_PLAN_TOOL_ID) : role)]);

        Assert.That(AgentHarnessValidator.Validate(team), Is.EqualTo(new[] { new AgentHarnessIssue(AgentHarnessIssueKind.NO_ENDING_TOOL, "review") }));
    }

    [Test]
    public void ATeamOfTheAppKeepsItsIdWhateverAPluginDoes()
    {
        var registry = CreateRegistry(new PluginSource(new Harness(() => With(SingleRoleTeam(), name: "From a plugin"))), new CodeAgentHarnessSource([new Harness(() => With(SingleRoleTeam(), name: "From the app"))]));

        Assert.That(registry.GetDefinitions().Select(team => team.Name), Is.EqualTo(new[] { "From the app" }));
    }

    [Test]
    public void ASourceWhichFailsTakesNoOtherTeamAlong()
    {
        var registry = CreateRegistry(new BrokenSource(), new PluginSource(new Harness(() => throw new InvalidOperationException("Not this one."))), new CodeAgentHarnessSource([new Harness(SingleRoleTeam)]));

        Assert.That(registry.Find(TEST_TEAM), Is.Not.Null);
    }

    [Test]
    public void ATeamSpeaksTheLanguageOfTheMoment()
    {
        var names = new List<string> { "Team" };
        var registry = CreateRegistry(new PluginSource(new Harness(() => With(SingleRoleTeam(), name: names[^1]))));
        names.Add("Mannschaft");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.Find(TEST_TEAM)!.Name, Is.EqualTo("Mannschaft"));
            Assert.That(registry.GetDefinitions()[0].Name, Is.EqualTo("Mannschaft"));
        }
    }

    [Test]
    public void ATaskStartsWithTheDefaultOfTheAppWhenTheChosenTeamIsGone()
    {
        var registry = CreateRegistry(new PluginSource(new Harness(SingleRoleTeam), new Harness(() => With(SingleRoleTeam(), id: AgentHarnessId.BUSINESS_TEAM))));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.FindDefault(TEST_TEAM)!.Id, Is.EqualTo(TEST_TEAM));
            Assert.That(registry.FindDefault(new("gone"))!.Id, Is.EqualTo(AgentHarnessId.BUSINESS_TEAM));
        }
    }

    [Test]
    public void ATeamComesAndGoesWithItsPlugin()
    {
        var source = new PluginSource();
        var registry = CreateRegistry(source);
        Assert.That(registry.Find(TEST_TEAM), Is.Null);

        source.Harnesses = [new Harness(SingleRoleTeam)];
        registry.Rebuild();
        Assert.That(registry.Find(TEST_TEAM), Is.Not.Null);

        source.Harnesses = [];
        registry.Rebuild();
        Assert.That(registry.Find(TEST_TEAM), Is.Null);
    }

    private static AgentHarnessRegistry CreateRegistry(params IAgentHarnessSource[] sources) => new(sources, NullLogger<AgentHarnessRegistry>.Instance);

    private static TestCaseData Broken(AgentHarnessIssueKind expectedKind, AgentHarnessDefinition definition) => new TestCaseData(expectedKind, definition).SetArgDisplayNames(expectedKind.ToString());

    private static AgentHarnessDefinition TeamWith(params AgentRoleDefinition[] roles) => Team(SingleRoleTeam().Flow, roles);

    private static AgentHarnessDefinition With(AgentHarnessDefinition team, AgentHarnessId? id = null, string? name = null) => new()
    {
        Id = id ?? team.Id,
        Name = name ?? team.Name,
        Description = team.Description,
        Icon = team.Icon,
        Roles = team.Roles,
        Flow = team.Flow,
    };
}