using System.Text.Json.Serialization;

namespace AIStudio.Agents.Harnesses;

/// <summary>
/// The ID of an agent team, e.g., business_team. Sessions and settings keep it, so the ID of a team never changes.
/// </summary>
[JsonConverter(typeof(AgentTextIdJsonConverter<AgentHarnessId>))]
public readonly record struct AgentHarnessId : IAgentTextId<AgentHarnessId>
{
    /// <summary>
    /// The team for office work, which comes with the app and is the default.
    /// </summary>
    public static readonly AgentHarnessId BUSINESS_TEAM = new("business_team");

    /// <summary>
    /// The text, or null when there is none, so that an empty ID equals the default of this type.
    /// </summary>
    private readonly string? text;

    /// <summary>
    /// Takes a text for the ID of a team, without checking it.
    /// </summary>
    /// <param name="value">The text.</param>
    public AgentHarnessId(string value) => this.text = string.IsNullOrEmpty(value) ? null : value;

    /// <inheritdoc />
    public string Value => this.text ?? string.Empty;

    /// <inheritdoc />
    static AgentHarnessId IAgentTextId<AgentHarnessId>.Of(string value) => new(value);

    /// <inheritdoc />
    public override string ToString() => this.Value;
}