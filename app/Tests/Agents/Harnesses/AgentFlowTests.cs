using AIStudio.Agents.Harnesses;

using static AIStudio.Tests.Agents.Harnesses.TestTeams;

namespace AIStudio.Tests.Agents.Harnesses;

/// <summary>
/// Checks what the flow of an agent team says about its roles, and what is left of it without some of them.
/// </summary>
[TestFixture]
public sealed class AgentFlowTests
{
    [Test]
    public void ARoleMayOnlyDelegateWhereTheFlowSaysSo()
    {
        var flow = FullFlow();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(flow.GetRolesToDelegateTo("lead"), Is.EqualTo(new[] { "search", "compute" }));
            Assert.That(flow.GetRolesToDelegateTo("review"), Is.Empty);
            Assert.That(flow.GetRolesToDelegateTo("search"), Is.Empty, "A delegation leads in one direction only.");
            Assert.That(flow.GetRolesToDelegateTo("stranger"), Is.Empty);
        }
    }

    [Test]
    public void OnlyAStationWithADecisionDecides()
    {
        var flow = FullFlow();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(flow.IsDecidedBy("review"), Is.True);
            Assert.That(flow.IsDecidedBy("lead"), Is.False);
            Assert.That(flow.IsDecidedBy("search"), Is.False);
            Assert.That(flow.IsDecidedBy("stranger"), Is.False);
        }
    }

    [Test]
    public void AStationKeepsItsOtherRoles()
    {
        var flow = FullFlow();
        var effectiveFlow = flow.Without(new HashSet<string> { "compute" });
        using (Assert.EnterMultipleScope())
        {
            Assert.That(effectiveFlow.FindStationOfRole("search")!.RoleIds, Is.EqualTo(new[] { "search" }));
            Assert.That(effectiveFlow.FindStationOfRole("compute"), Is.Null);
            Assert.That(effectiveFlow.Handovers, Has.Count.EqualTo(flow.Handovers.Count));
            Assert.That(AgentFlowValidator.Validate(effectiveFlow, ["plan", "lead", "search", "review"]), Is.Empty);
            Assert.That(flow.FindStationOfRole("compute"), Is.Not.Null, "The flow of the team itself stays as it is.");
        }
    }

    [Test]
    public void AStationGoesWithItsLastRole()
    {
        var flow = FullFlow().Without(new HashSet<string> { "search", "compute" });
        using (Assert.EnterMultipleScope())
        {
            Assert.That(flow.Stations.Select(station => station.Id), Does.Not.Contain("work"));
            Assert.That(flow.Handovers.Where(handover => handover.Kind is AgentFlowHandoverKind.DELEGATION), Is.Empty);
            Assert.That(AgentFlowValidator.Validate(flow, ["plan", "lead", "review"]), Is.Empty);
        }
    }

    [Test]
    public void AFlowWithoutARoleOnItsMainWayFallsApart()
    {
        Assert.That(AgentFlowValidator.Validate(FullFlow().Without(new HashSet<string> { "review" }), ["plan", "lead", "search", "compute"]), Is.Not.Empty);
    }

    [Test]
    public void EverythingElseOfAStationStays()
    {
        var station = FullFlow().Without(new HashSet<string>()).FindStationOfRole("review")!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(station.Id, Is.EqualTo("review"));
            Assert.That(station.Name, Is.EqualTo("review"));
            Assert.That(station.Kind, Is.EqualTo(AgentFlowStationKind.ROLES));
            Assert.That(station.IsRequired, Is.True);
        }
    }
}