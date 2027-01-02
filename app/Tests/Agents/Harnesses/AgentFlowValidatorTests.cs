using AIStudio.Agents.Harnesses;

using static AIStudio.Tests.Agents.Harnesses.TestTeams;

namespace AIStudio.Tests.Agents.Harnesses;

/// <summary>
/// Checks each rule which the flow of an agent team has to keep to.
/// </summary>
[TestFixture]
public sealed class AgentFlowValidatorTests
{
    private static readonly AgentRoleId[] ROLE_IDS_OF_THE_FULL_FLOW = [new("plan"), new("lead"), new("search"), new("compute"), new("review")];

    private static IEnumerable<TestCaseData> BrokenFlows()
    {
        // The stations:
        yield return Broken("NoTask", AgentHarnessIssueKind.NOT_EXACTLY_ONE_TASK, string.Empty, flow => flow.Stations.RemoveAll(station => station.Kind is AgentFlowStationKind.TASK));
        yield return Broken("TwoTasks", AgentHarnessIssueKind.NOT_EXACTLY_ONE_TASK, string.Empty, flow => flow.Stations.Add(new() { Id = new("another_task"), Kind = AgentFlowStationKind.TASK }));
        yield return Broken("NoResult", AgentHarnessIssueKind.NO_RESULT, string.Empty, flow => flow.Stations.RemoveAll(station => station.Kind is AgentFlowStationKind.RESULT));
        yield return Broken("InvalidId", AgentHarnessIssueKind.INVALID_STATION_ID, "Not valid", flow => flow.Stations.Add(Result("Not valid")));
        yield return Broken("DuplicateId", AgentHarnessIssueKind.DUPLICATE_STATION_ID, RESULT, flow => flow.Stations.Add(Result()));
        yield return Broken("UnknownKind", AgentHarnessIssueKind.UNKNOWN_STATION_KIND, RESULT, flow => StationOf(flow, RESULT).Kind = AgentFlowStationKind.UNKNOWN);
        yield return Broken("UndefinedKind", AgentHarnessIssueKind.UNKNOWN_STATION_KIND, RESULT, flow => StationOf(flow, RESULT).Kind = (AgentFlowStationKind)99);
        yield return Broken("StationWithoutRole", AgentHarnessIssueKind.STATION_WITHOUT_ROLE, "lead", flow => StationOf(flow, "lead").RoleIds.Clear());
        yield return Broken("RoleAtTheResult", AgentHarnessIssueKind.ROLE_AT_WRONG_STATION, RESULT, flow => StationOf(flow, RESULT).RoleIds.Add(new("lead")));
        yield return Broken("RequiredDecision", AgentHarnessIssueKind.ROLE_AT_WRONG_STATION, "approval", flow => StationOf(flow, "approval").IsRequired = true);
        yield return Broken("UnknownRole", AgentHarnessIssueKind.UNKNOWN_ROLE, "stranger", flow => StationOf(flow, "work").RoleIds.Add(new("stranger")));
        yield return Broken("ForgottenRole", AgentHarnessIssueKind.ROLE_WITHOUT_STATION, "compute", flow => StationOf(flow, "work").RoleIds.Remove(new("compute")));
        yield return Broken("RoleAtTwoStations", AgentHarnessIssueKind.ROLE_AT_SEVERAL_STATIONS, "lead", flow => StationOf(flow, "work").RoleIds.Add(new("lead")));

        // The handovers:
        yield return Broken("UnknownHandover", AgentHarnessIssueKind.UNKNOWN_HANDOVER_KIND, "'lead' to 'review'", flow => HandoverOf(flow, "lead", "review").Kind = AgentFlowHandoverKind.UNKNOWN);
        yield return Broken("HandoverToNowhere", AgentHarnessIssueKind.UNKNOWN_HANDOVER_STATION, "'lead' to 'nowhere'", flow => flow.Handovers.Add(Delegation("lead", "nowhere")));
        yield return Broken("SameHandoverTwice", AgentHarnessIssueKind.DUPLICATE_HANDOVER, "'lead' to 'work'", flow => flow.Handovers.Add(Delegation("lead", "work")));
        yield return Broken("BackToTheTask", AgentHarnessIssueKind.HANDOVER_TO_TASK, "'review' to 'task'", flow => flow.Handovers.Add(Next("review", TASK, AgentFlowOutcome.NEEDS_CHANGES, maximumTimes: 1)));
        yield return Broken("BeyondTheResult", AgentHarnessIssueKind.HANDOVER_FROM_RESULT, "'result' to 'review'", flow => flow.Handovers.Add(Next(RESULT, "review", maximumTimes: 1)));
        yield return Broken("DelegationToTheUser", AgentHarnessIssueKind.INVALID_DELEGATION, "'lead' to 'approval'", flow => flow.Handovers.Add(Delegation("lead", "approval")));
        yield return Broken("DelegationToItself", AgentHarnessIssueKind.INVALID_DELEGATION, "'lead' to 'lead'", flow => flow.Handovers.Add(Delegation("lead", "lead")));
        yield return Broken("DelegationWithMaximum", AgentHarnessIssueKind.INVALID_DELEGATION, "'lead' to 'work'", flow => HandoverOf(flow, "lead", "work").MaximumTimes = 3);
        yield return Broken("MaximumOfZero", AgentHarnessIssueKind.INVALID_MAXIMUM, "'review' to 'lead'", flow => HandoverOf(flow, "review", "lead").MaximumTimes = 0);

        // Where the work goes:
        yield return Broken("DelegatedWorkGoesOn", AgentHarnessIssueKind.DELEGATED_STATION_HANDS_ON, "work", flow => flow.Handovers.Add(Next("work", "review")));
        yield return Broken("TwoWaysWithoutOutcome", AgentHarnessIssueKind.UNCLEAR_DECISION, "review", flow => flow.Handovers.ForEach(handover => handover.Outcome = handover.From.Value is "review" ? AgentFlowOutcome.DONE : handover.Outcome));
        yield return Broken("ApprovalWithoutTheOtherWay", AgentHarnessIssueKind.UNCLEAR_DECISION, "approval", flow => flow.Handovers.Remove(HandoverOf(flow, "approval", "plan")));
        yield return Broken("DecisionOfSeveralRoles", AgentHarnessIssueKind.UNCLEAR_DECISION, "review", flow => MoveRole(flow, new("compute"), "review"));
        yield return Broken("IslandOfItsOwn", AgentHarnessIssueKind.UNREACHABLE_STATION, "approval", flow => HandoverOf(flow, "plan", "approval").To = new("lead"));
        yield return Broken("NoWayToTheResult", AgentHarnessIssueKind.DEAD_END, "lead", flow => HandoverOf(flow, "lead", "review").To = new("plan"));
        yield return Broken("EndlessReview", AgentHarnessIssueKind.ENDLESS_CIRCLE, "review", flow => HandoverOf(flow, "review", "lead").MaximumTimes = null);
        yield return Broken("DelegationInCircles", AgentHarnessIssueKind.ENDLESS_CIRCLE, "work", flow => flow.Handovers.Add(Delegation("work", "lead")));
        yield return Broken("WayAroundTheReview", AgentHarnessIssueKind.REQUIRED_STATION_AVOIDABLE, "review", flow =>
        {
            flow.Handovers.Remove(HandoverOf(flow, "approval", "plan"));
            flow.Handovers.Add(Next("approval", RESULT, AgentFlowOutcome.NEEDS_CHANGES));
        });
    }

    [Test]
    public void AFlowWithEveryKindOfStationIsSound()
    {
        Assert.That(AgentFlowValidator.Validate(FullFlow(), ROLE_IDS_OF_THE_FULL_FLOW), Is.Empty);
    }

    [Test]
    public void OneRoleIsEnough()
    {
        Assert.That(AgentHarnessValidator.Validate(SingleRoleTeam()), Is.Empty, "The agent of a later version plans, delegates, and reviews nothing.");
    }

    [TestCaseSource(nameof(BrokenFlows))]
    public void EveryRuleNamesWhatBreaksIt(AgentHarnessIssueKind expectedKind, string expectedSubject, Action<AgentFlow> breakIt)
    {
        var flow = FullFlow();
        breakIt(flow);

        Assert.That(AgentFlowValidator.Validate(flow, ROLE_IDS_OF_THE_FULL_FLOW), Does.Contain(new AgentHarnessIssue(expectedKind, expectedSubject)));
    }

    [Test]
    public void EveryRuleHasATest()
    {
        var tested = BrokenFlows().Select(testCase => (AgentHarnessIssueKind)testCase.Arguments[0]!).Distinct();
        var rulesOfTheFlow = Enum.GetValues<AgentHarnessIssueKind>().Where(kind => kind >= AgentHarnessIssueKind.NOT_EXACTLY_ONE_TASK);

        Assert.That(tested, Is.EquivalentTo(rulesOfTheFlow));
    }

    [Test]
    public void AnEmptyFlowIsNotSound()
    {
        Assert.That(AgentFlowValidator.Validate(new(), []), Is.Not.Empty);
    }

    [Test]
    public void EveryIssueIsExplained()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var kind in Enum.GetValues<AgentHarnessIssueKind>())
                Assert.That(new AgentHarnessIssue(kind, "some_id").Description, Does.EndWith(".").And.Not.EqualTo(kind.ToString()));
        }
    }

    private static TestCaseData Broken(string name, AgentHarnessIssueKind expectedKind, string expectedSubject, Action<AgentFlow> breakIt) => new TestCaseData(expectedKind, expectedSubject, breakIt).SetArgDisplayNames(name);

    private static AgentFlowStation StationOf(AgentFlow flow, string id) => flow.Stations.Single(station => station.Id.Value == id);

    private static AgentFlowHandover HandoverOf(AgentFlow flow, string from, string to) => flow.Handovers.Single(handover => handover.From.Value == from && handover.To.Value == to);

    private static void MoveRole(AgentFlow flow, AgentRoleId roleId, string stationId)
    {
        flow.FindStationOfRole(roleId)!.RoleIds.Remove(roleId);
        StationOf(flow, stationId).RoleIds.Add(roleId);
    }
}