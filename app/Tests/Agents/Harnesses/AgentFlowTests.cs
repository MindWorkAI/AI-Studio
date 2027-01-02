using AIStudio.Agents.Harnesses;

using static AIStudio.Tests.Agents.Harnesses.TestTeams;

namespace AIStudio.Tests.Agents.Harnesses;

/// <summary>
/// Checks what the flow of an agent team says about its roles, and what is left of it without some of them.
/// </summary>
[TestFixture]
public sealed class AgentFlowTests
{
    private static readonly AgentRoleId PLAN = new("plan");
    private static readonly AgentRoleId LEAD = new("lead");
    private static readonly AgentRoleId SEARCH = new("search");
    private static readonly AgentRoleId COMPUTE = new("compute");
    private static readonly AgentRoleId REVIEW = new("review");
    private static readonly AgentRoleId STRANGER = new("stranger");

    [Test]
    public void ARoleMayOnlyDelegateWhereTheFlowSaysSo()
    {
        var flow = FullFlow();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(flow.GetRolesToDelegateTo(LEAD), Is.EqualTo(new[] { SEARCH, COMPUTE }));
            Assert.That(flow.GetRolesToDelegateTo(REVIEW), Is.Empty);
            Assert.That(flow.GetRolesToDelegateTo(SEARCH), Is.Empty, "A delegation leads in one direction only.");
            Assert.That(flow.GetRolesToDelegateTo(STRANGER), Is.Empty);
        }
    }

    [Test]
    public void OnlyAStationWithADecisionDecides()
    {
        var flow = FullFlow();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(flow.IsDecidedBy(REVIEW), Is.True);
            Assert.That(flow.IsDecidedBy(LEAD), Is.False);
            Assert.That(flow.IsDecidedBy(SEARCH), Is.False);
            Assert.That(flow.IsDecidedBy(STRANGER), Is.False);
        }
    }

    [Test]
    public void AStationKeepsItsOtherRoles()
    {
        var flow = FullFlow();
        var effectiveFlow = flow.Without(new HashSet<AgentRoleId> { COMPUTE });
        using (Assert.EnterMultipleScope())
        {
            Assert.That(effectiveFlow.FindStationOfRole(SEARCH)!.RoleIds, Is.EqualTo(new[] { SEARCH }));
            Assert.That(effectiveFlow.FindStationOfRole(COMPUTE), Is.Null);
            Assert.That(effectiveFlow.Handovers, Has.Count.EqualTo(flow.Handovers.Count));
            Assert.That(AgentFlowValidator.Validate(effectiveFlow, [PLAN, LEAD, SEARCH, REVIEW]), Is.Empty);
            Assert.That(flow.FindStationOfRole(COMPUTE), Is.Not.Null, "The flow of the team itself stays as it is.");
        }
    }

    [Test]
    public void AStationGoesWithItsLastRole()
    {
        var flow = FullFlow().Without(new HashSet<AgentRoleId> { SEARCH, COMPUTE });
        using (Assert.EnterMultipleScope())
        {
            Assert.That(flow.Stations.Select(station => station.Id.Value), Does.Not.Contain("work"));
            Assert.That(flow.Handovers.Where(handover => handover.Kind is AgentFlowHandoverKind.DELEGATION), Is.Empty);
            Assert.That(AgentFlowValidator.Validate(flow, [PLAN, LEAD, REVIEW]), Is.Empty);
        }
    }

    [Test]
    public void AFlowWithoutARoleOnItsMainWayFallsApart()
    {
        Assert.That(AgentFlowValidator.Validate(FullFlow().Without(new HashSet<AgentRoleId> { REVIEW }), [PLAN, LEAD, SEARCH, COMPUTE]), Is.Not.Empty);
    }

    [Test]
    public void EverythingElseOfAStationStays()
    {
        var station = FullFlow().Without(new HashSet<AgentRoleId>()).FindStationOfRole(REVIEW)!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(station.Id.Value, Is.EqualTo("review"));
            Assert.That(station.Name, Is.EqualTo("review"));
            Assert.That(station.Kind, Is.EqualTo(AgentFlowStationKind.ROLES));
            Assert.That(station.IsRequired, Is.True);
        }
    }
}