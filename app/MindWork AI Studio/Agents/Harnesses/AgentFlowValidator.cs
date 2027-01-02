namespace AIStudio.Agents.Harnesses;

/// <summary>
/// Checks that the flow of an agent team says clearly how the team works, always comes to an end, and cannot avoid what is required.
/// </summary>
/// <remarks>
/// The user decides by the diagram of the flow whether they let a team work, and AI Studio holds the team to it. So a flow
/// with a gap is no matter of taste: a team with one is not offered at all, whether it comes with the app or with a plugin.
/// </remarks>
public static class AgentFlowValidator
{
    /// <summary>
    /// Checks a flow.
    /// </summary>
    /// <remarks>
    /// Where the work goes is checked only once every station and every handover is sound by itself, since the answers
    /// would mean nothing before.
    /// </remarks>
    /// <param name="flow">The flow.</param>
    /// <param name="roleIds">The IDs of all roles of the team.</param>
    /// <returns>Everything which is wrong with it. Empty for a sound flow.</returns>
    public static IReadOnlyList<AgentHarnessIssue> Validate(AgentFlow flow, IReadOnlyCollection<string> roleIds)
    {
        var issues = new List<AgentHarnessIssue>();
        issues.AddRange(CheckStations(flow, roleIds));
        issues.AddRange(CheckHandovers(flow));
        if (issues.Count is 0)
            issues.AddRange(CheckWays(flow));

        return issues;
    }

    private static IEnumerable<AgentHarnessIssue> CheckStations(AgentFlow flow, IReadOnlyCollection<string> roleIds)
    {
        if (flow.Stations.Count(station => station.Kind is AgentFlowStationKind.TASK) is not 1)
            yield return new(AgentHarnessIssueKind.NOT_EXACTLY_ONE_TASK);

        if (flow.Stations.All(station => station.Kind is not AgentFlowStationKind.RESULT))
            yield return new(AgentHarnessIssueKind.NO_RESULT);

        foreach (var stationId in DuplicatesOf(flow.Stations.Select(station => station.Id)))
            yield return new(AgentHarnessIssueKind.DUPLICATE_STATION_ID, stationId);

        foreach (var station in flow.Stations)
        {
            if (!AgentHarnessIds.IsValid(station.Id))
                yield return new(AgentHarnessIssueKind.INVALID_STATION_ID, station.Id);

            if (station.Kind is AgentFlowStationKind.UNKNOWN || !Enum.IsDefined(station.Kind))
                yield return new(AgentHarnessIssueKind.UNKNOWN_STATION_KIND, station.Id);
            else if (station.Kind is AgentFlowStationKind.ROLES && station.RoleIds.Count is 0)
                yield return new(AgentHarnessIssueKind.STATION_WITHOUT_ROLE, station.Id);
            else if (station.Kind is not AgentFlowStationKind.ROLES && (station.RoleIds.Count > 0 || station.IsRequired))
                yield return new(AgentHarnessIssueKind.ROLE_AT_WRONG_STATION, station.Id);
        }

        var rolesInFlow = flow.Stations.SelectMany(station => station.RoleIds).ToList();
        foreach (var roleId in DuplicatesOf(rolesInFlow))
            yield return new(AgentHarnessIssueKind.ROLE_AT_SEVERAL_STATIONS, roleId);

        foreach (var roleId in rolesInFlow.Except(roleIds, StringComparer.Ordinal))
            yield return new(AgentHarnessIssueKind.UNKNOWN_ROLE, roleId);

        foreach (var roleId in roleIds.Except(rolesInFlow, StringComparer.Ordinal))
            yield return new(AgentHarnessIssueKind.ROLE_WITHOUT_STATION, roleId);
    }

    private static IEnumerable<AgentHarnessIssue> CheckHandovers(AgentFlow flow)
    {
        foreach (var handover in DuplicatesOf(flow.Handovers.Select(NameOf)))
            yield return new(AgentHarnessIssueKind.DUPLICATE_HANDOVER, handover);

        foreach (var handover in flow.Handovers)
        {
            if (FindStation(flow, handover.From) is not { } from || FindStation(flow, handover.To) is not { } to)
            {
                yield return new(AgentHarnessIssueKind.UNKNOWN_HANDOVER_STATION, NameOf(handover));
                continue;
            }

            if (to.Kind is AgentFlowStationKind.TASK)
                yield return new(AgentHarnessIssueKind.HANDOVER_TO_TASK, NameOf(handover));

            if (from.Kind is AgentFlowStationKind.RESULT)
                yield return new(AgentHarnessIssueKind.HANDOVER_FROM_RESULT, NameOf(handover));

            switch (handover.Kind)
            {
                case AgentFlowHandoverKind.NEXT:
                    if (handover.MaximumTimes is < 1)
                        yield return new(AgentHarnessIssueKind.INVALID_MAXIMUM, NameOf(handover));
                    break;

                case AgentFlowHandoverKind.DELEGATION:
                    if (from.Kind is not AgentFlowStationKind.ROLES || to.Kind is not AgentFlowStationKind.ROLES || from.Id == to.Id || handover.Outcome is not AgentFlowOutcome.DONE || handover.MaximumTimes is not null)
                        yield return new(AgentHarnessIssueKind.INVALID_DELEGATION, NameOf(handover));
                    break;

                default:
                    yield return new(AgentHarnessIssueKind.UNKNOWN_HANDOVER_KIND, NameOf(handover));
                    break;
            }
        }
    }

    private static IEnumerable<AgentHarnessIssue> CheckWays(AgentFlow flow)
    {
        var next = flow.Handovers.Where(handover => handover.Kind is AgentFlowHandoverKind.NEXT).ToList();
        var delegations = flow.Handovers.Where(handover => handover.Kind is AgentFlowHandoverKind.DELEGATION).ToList();
        var delegatedStationIds = delegations.Select(handover => handover.To).ToHashSet(StringComparer.Ordinal);

        foreach (var station in flow.Stations)
        {
            var outcomes = next.Where(handover => handover.From == station.Id).Select(handover => handover.Outcome).Order().ToList();
            if (delegatedStationIds.Contains(station.Id))
            {
                if (outcomes.Count > 0)
                    yield return new(AgentHarnessIssueKind.DELEGATED_STATION_HANDS_ON, station.Id);
            }
            else if (!IsClear(station, outcomes))
                yield return new(AgentHarnessIssueKind.UNCLEAR_DECISION, station.Id);
        }

        //
        // Whoever gets work delegated reports back, so from there, the work gets to the result through the station which
        // delegated it:
        //
        var task = flow.Stations.Single(station => station.Kind is AgentFlowStationKind.TASK);
        var forward = next.Concat(delegations).ToLookup(handover => handover.From, handover => handover.To, StringComparer.Ordinal);
        var reached = ReachedFrom([task.Id], forward);

        var results = flow.Stations.Where(station => station.Kind is AgentFlowStationKind.RESULT).Select(station => station.Id).ToList();
        var backward = next.Select(handover => KeyValuePair.Create(handover.To, handover.From))
            .Concat(delegations.Select(handover => KeyValuePair.Create(handover.From, handover.To)))
            .ToLookup(way => way.Key, way => way.Value, StringComparer.Ordinal);
        var leadingToResult = ReachedFrom(results, backward);

        foreach (var station in flow.Stations)
        {
            if (!reached.Contains(station.Id))
                yield return new(AgentHarnessIssueKind.UNREACHABLE_STATION, station.Id);

            if (!leadingToResult.Contains(station.Id))
                yield return new(AgentHarnessIssueKind.DEAD_END, station.Id);
        }

        //
        // A circle ends when one of its handovers has a maximum, or when the user decides on the way. Whatever is left must
        // have none. Delegations form circles of their own, one station handing its work to the other and back:
        //
        var userDecisions = flow.Stations.Where(station => station.Kind is AgentFlowStationKind.USER_DECISION).Select(station => station.Id).ToHashSet(StringComparer.Ordinal);
        var endless = next.Where(handover => handover.MaximumTimes is null && !userDecisions.Contains(handover.From) && !userDecisions.Contains(handover.To)).ToLookup(handover => handover.From, handover => handover.To, StringComparer.Ordinal);
        var delegating = delegations.ToLookup(handover => handover.From, handover => handover.To, StringComparer.Ordinal);
        foreach (var station in flow.Stations.Where(station => LeadsBackTo(station.Id, endless) || LeadsBackTo(station.Id, delegating)))
            yield return new(AgentHarnessIssueKind.ENDLESS_CIRCLE, station.Id);

        foreach (var station in flow.Stations.Where(station => station.IsRequired))
        {
            var withoutIt = next.Where(handover => handover.To != station.Id).ToLookup(handover => handover.From, handover => handover.To, StringComparer.Ordinal);
            if (ReachedFrom([task.Id], withoutIt).Overlaps(results))
                yield return new(AgentHarnessIssueKind.REQUIRED_STATION_AVOIDABLE, station.Id);
        }
    }

    /// <summary>
    /// Whether it is clear where the work goes from a station.
    /// </summary>
    private static bool IsClear(AgentFlowStation station, IReadOnlyList<AgentFlowOutcome> outcomes) => outcomes switch
    {
        [] => station.Kind is AgentFlowStationKind.RESULT,
        [AgentFlowOutcome.DONE] => station.Kind is not AgentFlowStationKind.USER_DECISION,
        [AgentFlowOutcome.APPROVED, AgentFlowOutcome.NEEDS_CHANGES] => station.Kind is AgentFlowStationKind.USER_DECISION || station is { Kind: AgentFlowStationKind.ROLES, RoleIds.Count: 1 },

        _ => false,
    };

    private static bool LeadsBackTo(string stationId, ILookup<string, string> ways) => ReachedFrom(ways[stationId], ways).Contains(stationId);

    private static HashSet<string> ReachedFrom(IEnumerable<string> startIds, ILookup<string, string> ways)
    {
        var reached = new HashSet<string>(StringComparer.Ordinal);
        var waiting = new Queue<string>(startIds);
        while (waiting.TryDequeue(out var stationId))
        {
            if (!reached.Add(stationId))
                continue;

            foreach (var nextId in ways[stationId])
                waiting.Enqueue(nextId);
        }

        return reached;
    }

    private static AgentFlowStation? FindStation(AgentFlow flow, string stationId) => flow.Stations.FirstOrDefault(station => station.Id == stationId);

    private static IEnumerable<string> DuplicatesOf(IEnumerable<string> ids) => ids.GroupBy(id => id, StringComparer.Ordinal).Where(group => group.Skip(1).Any()).Select(group => group.Key);

    private static string NameOf(AgentFlowHandover handover) => $"'{handover.From}' to '{handover.To}'";
}