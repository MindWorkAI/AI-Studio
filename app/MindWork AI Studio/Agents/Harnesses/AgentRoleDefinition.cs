namespace AIStudio.Agents.Harnesses;

/// <summary>
/// One role of an agent team: what it is there for, what its model is told, and which tools it gets.
/// </summary>
public sealed class AgentRoleDefinition
{
    /// <summary>
    /// The ID of the role within its team, e.g., research. The models read it as well.
    /// </summary>
    public required AgentRoleId Id { get; init; }

    /// <summary>
    /// The name of the role, in the language of the app. It names the work rather than a person, e.g., Research.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// What the role does, in the language of the app.
    /// </summary>
    public required string Description { get; init; }

    /// <summary>
    /// The icon of the role, an entry of AppIcons.
    /// </summary>
    public required string Icon { get; init; }

    /// <summary>
    /// What the role is there for, in a sentence in US English for the models which plan and delegate.
    /// </summary>
    public required string Purpose { get; init; }

    /// <summary>
    /// What the model of the role is told, in US English.
    /// </summary>
    public required string SystemPrompt { get; init; }

    /// <summary>
    /// The tools the role gets, by their own IDs, each of them out of AgentToolCatalog.
    /// </summary>
    /// <remarks>
    /// Single tools, never a collection, so that no tool reaches a role unnoticed. What is switched off or not set up
    /// right now is missing in a run, see AgentTeamReadiness.
    /// </remarks>
    public IReadOnlyList<string> ToolIds { get; init; } = [];

    /// <summary>
    /// The tools with which the role steers the work itself, such as the one which hands in a report, in the order its model gets them, see AgentControlTools.
    /// </summary>
    public IReadOnlyList<string> ControlToolIds { get; init; } = [];

    /// <summary>
    /// The tools of which the role needs at least one. Without any of them, the team works without the role. Empty for a role which can always work.
    /// </summary>
    public IReadOnlyList<string> RequiresAnyOf { get; init; } = [];

    /// <summary>
    /// What a single run of the role may use at most.
    /// </summary>
    public required AgentRunLimits Limits { get; init; }
}