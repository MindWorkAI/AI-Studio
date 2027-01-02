namespace AIStudio.Agents.Harnesses;

/// <summary>
/// How an agent team works: its stations, and the ways between them.
/// </summary>
/// <remarks>
/// Every team has to describe its flow. AI Studio draws the diagram from it, which the user sees before they start the
/// team, and holds the team to it: what does not stand here cannot happen. AgentFlowValidator says which flows are
/// sound.<br/><br/>
///
/// A session keeps the flow it was started with, so an old session still shows how its team worked, also after the team
/// changed or is gone, e.g., with its plugin.
/// </remarks>
public sealed class AgentFlow
{
    /// <summary>
    /// The stations, in the order in which the diagram shows them.
    /// </summary>
    public List<AgentFlowStation> Stations { get; set; } = [];

    /// <summary>
    /// The ways between the stations.
    /// </summary>
    public List<AgentFlowHandover> Handovers { get; set; } = [];

    /// <summary>
    /// The station at which a role works.
    /// </summary>
    /// <param name="roleId">The ID of the role.</param>
    /// <returns>The station, or null when the role is no part of this flow.</returns>
    public AgentFlowStation? FindStationOfRole(string roleId) => this.Stations.FirstOrDefault(station => station.RoleIds.Contains(roleId, StringComparer.Ordinal));

    /// <summary>
    /// The roles to which a role may delegate work.
    /// </summary>
    /// <param name="roleId">The ID of the role which delegates.</param>
    /// <returns>The IDs of the roles, in the order of the stations. Empty when the role delegates nothing.</returns>
    public IReadOnlyList<string> GetRolesToDelegateTo(string roleId)
    {
        if (this.FindStationOfRole(roleId) is not { } station)
            return [];

        var targets = this.Handovers.Where(handover => handover.Kind is AgentFlowHandoverKind.DELEGATION && handover.From == station.Id).Select(handover => handover.To).ToHashSet(StringComparer.Ordinal);
        return [..this.Stations.Where(target => targets.Contains(target.Id)).SelectMany(target => target.RoleIds)];
    }

    /// <summary>
    /// Whether a role decides where the work goes, such as a review which approves a result or asks for changes.
    /// </summary>
    /// <param name="roleId">The ID of the role.</param>
    public bool IsDecidedBy(string roleId) => this.FindStationOfRole(roleId) is { } station && this.Handovers.Any(handover => handover.Kind is AgentFlowHandoverKind.NEXT && handover.From == station.Id && handover.Outcome is not AgentFlowOutcome.DONE);

    /// <summary>
    /// The flow as it is while some roles cannot work, e.g., because their tools are switched off.
    /// </summary>
    /// <remarks>
    /// A station which loses its last role goes as well, with every way to and from it. The flow which is left may have
    /// fallen apart: then the team cannot work without these roles, as AgentFlowValidator says.
    /// </remarks>
    /// <param name="roleIds">The IDs of the roles to leave out.</param>
    /// <returns>A new flow.</returns>
    public AgentFlow Without(IReadOnlySet<string> roleIds)
    {
        var stations = this.Stations
            .Select(station => new AgentFlowStation { Id = station.Id, Kind = station.Kind, Name = station.Name, RoleIds = [..station.RoleIds.Where(roleId => !roleIds.Contains(roleId))], IsRequired = station.IsRequired })
            .Where(station => station.Kind is not AgentFlowStationKind.ROLES || station.RoleIds.Count > 0)
            .ToList();

        var stationIds = stations.Select(station => station.Id).ToHashSet(StringComparer.Ordinal);
        return new() { Stations = stations, Handovers = [..this.Handovers.Where(handover => stationIds.Contains(handover.From) && stationIds.Contains(handover.To))] };
    }
}