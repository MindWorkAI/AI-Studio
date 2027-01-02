using AIStudio.Settings;
using AIStudio.Settings.DataModel;

namespace AIStudio.Agents.Harnesses;

/// <summary>
/// Finds the provider which works for a role of an agent team.
/// </summary>
/// <remarks>
/// Somebody may choose a provider for a role, for a whole team, or for neither, see AgentRoleProviders. A provider which is
/// gone, prohibited, or trusted too little for the agent team is passed over, as everywhere else in the app. Whether it is
/// trusted enough for what a run reads is another question, which the restrictions of the run answer.
/// </remarks>
public sealed class AgentRoleProviderResolver(SettingsManager settingsManager)
{
    /// <summary>
    /// Finds the provider of a role.
    /// </summary>
    /// <param name="harnessId">The ID of the team.</param>
    /// <param name="roleId">The ID of the role.</param>
    /// <param name="sessionProviderId">The provider chosen for this role in a session, or null without one.</param>
    /// <returns>The provider, or Provider.NONE when not even the default of the app may work for the agent team.</returns>
    public Settings.Provider Resolve(AgentHarnessId harnessId, AgentRoleId roleId, string? sessionProviderId = null)
    {
        var settings = settingsManager.ConfigurationData.AgentMode;
        var candidates = AgentRoleProviders.CandidatesOf(harnessId, roleId, sessionProviderId, settings.ProviderByRole, DataAgentMode.IsProviderByRoleLocked, settings.UserProviderByRole);
        foreach (var providerId in candidates)
        {
            var provider = settingsManager.GetProviderById(providerId);
            if (settingsManager.IsProviderConfident(provider, Tools.Components.AGENT_MODE))
                return provider;
        }

        return settingsManager.GetPreselectedProvider(Tools.Components.AGENT_MODE);
    }
}