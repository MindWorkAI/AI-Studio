using AIStudio.Agents.Harnesses;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Agents.Harnesses;

/// <summary>
/// Checks what a team says about itself while some of its tools are missing.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class AgentTeamReadinessTests : ToolRegistryTestBase
{
    private static readonly string[] ALL_TOOLS = [ToolSelectionRules.WEB_SEARCH_TOOL_ID, ToolSelectionRules.READ_FILE_TOOL_ID, ToolSelectionRules.CALCULATE_TOOL_ID];

    [Test]
    public void ATeamWithAllItsToolsWorksAsItDescribesItself()
    {
        var readiness = AgentTeamReadiness.Of(TestTeams.FullTeam(), areToolsEnabled: true, ALL_TOOLS.ToHashSet());
        using (Assert.EnterMultipleScope())
        {
            Assert.That(readiness.CanWork, Is.True);
            Assert.That(readiness.Roles.Select(role => role.CanWork), Has.All.True);
            Assert.That(readiness.Flow.Stations.Select(station => station.Id), Is.EqualTo(readiness.Definition.Flow.Stations.Select(station => station.Id)));
            Assert.That(RoleOf(readiness, "search").Rights, Is.EqualTo(AgentToolRights.SEARCHES_THE_WEB | AgentToolRights.READS_PRIVATE_CONTENT));
            Assert.That(RoleOf(readiness, "lead").Rights, Is.EqualTo(AgentToolRights.NONE));
        }
    }

    [Test]
    public void ARoleWithoutItsToolsIsMissingInTheFlow()
    {
        var readiness = AgentTeamReadiness.Of(TestTeams.FullTeam(), areToolsEnabled: true, ALL_TOOLS.Except([ToolSelectionRules.CALCULATE_TOOL_ID]).ToHashSet());
        using (Assert.EnterMultipleScope())
        {
            Assert.That(readiness.CanWork, Is.True, "The team works without it.");
            Assert.That(RoleOf(readiness, "compute").CanWork, Is.False);
            Assert.That(readiness.Flow.FindStationOfRole(new("compute")), Is.Null);
            Assert.That(readiness.Definition.Flow.FindStationOfRole(new("compute")), Is.Not.Null);
        }
    }

    [Test]
    public void ARoleKeepsNoRightWhoseToolIsMissing()
    {
        var readiness = AgentTeamReadiness.Of(TestTeams.FullTeam(), areToolsEnabled: true, new HashSet<string> { ToolSelectionRules.READ_FILE_TOOL_ID });
        var search = RoleOf(readiness, "search");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(search.CanWork, Is.False, "Reading files does not replace the search.");
            Assert.That(search.ToolIds, Is.EqualTo(new[] { ToolSelectionRules.READ_FILE_TOOL_ID }));
            Assert.That(search.Rights, Is.EqualTo(AgentToolRights.READS_PRIVATE_CONTENT));
        }
    }

    [Test]
    public void ATeamWithoutARoleItNeedsSaysWhichOneIsMissing()
    {
        var readiness = AgentTeamReadiness.Of(TestTeams.FullTeam(), areToolsEnabled: true, new HashSet<string> { ToolSelectionRules.WEB_SEARCH_TOOL_ID });
        using (Assert.EnterMultipleScope())
        {
            Assert.That(readiness.CanWork, Is.False);
            Assert.That(readiness.BlockReason, Does.Contain("Test team").And.Contain("Name of review"));
        }
    }

    [Test]
    public void ATeamWithoutAnyToolCannotEvenReport()
    {
        var readiness = AgentTeamReadiness.Of(TestTeams.SingleRoleTeam(), areToolsEnabled: false, ALL_TOOLS.ToHashSet());
        using (Assert.EnterMultipleScope())
        {
            Assert.That(readiness.CanWork, Is.False);
            Assert.That(readiness.BlockReason, Does.Contain("organization"));
            Assert.That(readiness.Roles.SelectMany(role => role.ToolIds), Is.Empty);
        }
    }

    [Test]
    public async Task TheSettingsDecideWhichToolsATeamHas()
    {
        this.SettingsManager.ConfigurationData.Tools.UserDisabledToolIds.Add(ToolSelectionRules.WEB_SEARCH_TOOL_ID);
        var registry = this.CreateRegistry(ALL_TOOLS.Select(toolId => new TestTool(Definition(toolId)) { OutboundData = ToolOutboundData.NONE }).ToArray());
        var readiness = await new AgentTeamReadinessService(registry, this.SettingsManager).CheckAsync(TestTeams.FullTeam());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(readiness.CanWork, Is.True);
            Assert.That(RoleOf(readiness, "search").ToolIds, Is.EqualTo(new[] { ToolSelectionRules.READ_FILE_TOOL_ID }), "The user switched the web search off.");
            Assert.That(RoleOf(readiness, "compute").ToolIds, Is.EqualTo(new[] { ToolSelectionRules.CALCULATE_TOOL_ID }));
        }
    }

    private static AgentRoleReadiness RoleOf(AgentTeamReadiness readiness, string roleId) => readiness.Roles.Single(role => role.Role.Id.Value == roleId);
}