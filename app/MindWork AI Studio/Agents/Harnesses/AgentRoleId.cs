using System.Text.Json.Serialization;

namespace AIStudio.Agents.Harnesses;

/// <summary>
/// The ID of a role within its agent team, e.g., research. The models read and write it as well.
/// </summary>
[JsonConverter(typeof(AgentTextIdJsonConverter<AgentRoleId>))]
public readonly record struct AgentRoleId : IAgentTextId<AgentRoleId>
{
    /// <summary>
    /// The text, or null when there is none, so that an empty ID equals the default of this type.
    /// </summary>
    private readonly string? text;

    /// <summary>
    /// Takes a text for the ID of a role, without checking it.
    /// </summary>
    /// <param name="value">The text.</param>
    public AgentRoleId(string value) => this.text = string.IsNullOrEmpty(value) ? null : value;

    /// <inheritdoc />
    public string Value => this.text ?? string.Empty;

    /// <inheritdoc />
    static AgentRoleId IAgentTextId<AgentRoleId>.Of(string value) => new(value);

    /// <inheritdoc />
    public override string ToString() => this.Value;
}