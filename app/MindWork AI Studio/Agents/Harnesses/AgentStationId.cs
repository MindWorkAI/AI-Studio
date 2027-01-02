using System.Text.Json.Serialization;

namespace AIStudio.Agents.Harnesses;

/// <summary>
/// The ID of a station within the flow of its agent team, e.g., plan_approval.
/// </summary>
[JsonConverter(typeof(AgentTextIdJsonConverter<AgentStationId>))]
public readonly record struct AgentStationId : IAgentTextId<AgentStationId>
{
    /// <summary>
    /// The text, or null when there is none, so that an empty ID equals the default of this type.
    /// </summary>
    private readonly string? text;

    /// <summary>
    /// Takes a text for the ID of a station, without checking it.
    /// </summary>
    /// <param name="value">The text.</param>
    public AgentStationId(string value) => this.text = string.IsNullOrEmpty(value) ? null : value;

    /// <inheritdoc />
    public string Value => this.text ?? string.Empty;

    /// <inheritdoc />
    static AgentStationId IAgentTextId<AgentStationId>.Of(string value) => new(value);

    /// <inheritdoc />
    public override string ToString() => this.Value;
}