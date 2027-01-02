using AIStudio.Settings;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Agents.Harnesses;

/// <summary>
/// Finds out what an agent team could do right now, see AgentTeamReadiness.
/// </summary>
public sealed class AgentTeamReadinessService(ToolRegistry toolRegistry, SettingsManager settingsManager)
{
    /// <summary>
    /// Checks a team.
    /// </summary>
    /// <param name="definition">The team.</param>
    public async Task<AgentTeamReadiness> CheckAsync(AgentHarnessDefinition definition)
    {
        var wantedToolIds = definition.Roles.SelectMany(role => role.ToolIds).ToHashSet(StringComparer.Ordinal);
        var catalog = await toolRegistry.GetCatalogAsync(toolRegistry.GetDefinitionsForComponent(Tools.Components.AGENT_MODE).Where(tool => wantedToolIds.Contains(tool.Id)));
        var availableToolIds = catalog
            .Where(item => item.IsActive)
            .SelectMany(item => item.Tools)
            .Where(tool => tool.ConfigurationState.IsConfigured)
            .Select(tool => tool.Definition.Id)
            .ToHashSet(StringComparer.Ordinal);

        return AgentTeamReadiness.Of(definition, settingsManager.AreToolsEnabled(), availableToolIds);
    }
}