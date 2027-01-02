namespace AIStudio.Agents.Harnesses;

/// <summary>
/// Finds the provider somebody chose for a role of an agent team in the tables of the settings.
/// </summary>
/// <remarks>
/// An entry names a whole team by its ID, e.g., business_team, or one of its roles, e.g., business_team.research. Pure
/// functions, so that the order of who decides can be tested without providers; AgentRoleProviderResolver hands in the
/// tables and checks the providers.
/// </remarks>
public static class AgentRoleProviders
{
    private const char SEPARATOR = '.';

    /// <summary>
    /// The key of a role in the tables. The key of a team is its ID.
    /// </summary>
    /// <param name="harnessId">The ID of the team.</param>
    /// <param name="roleId">The ID of the role.</param>
    public static string KeyOf(AgentHarnessId harnessId, AgentRoleId roleId) => $"{harnessId}{SEPARATOR}{roleId}";

    /// <summary>
    /// Whether a text may be a key of the tables. It says nothing about whether the team exists, which a plugin may bring.
    /// </summary>
    /// <param name="key">The text.</param>
    public static bool IsValidKey(string key)
    {
        var parts = key.Split(SEPARATOR);
        return parts.Length is 1 or 2 && parts.All(AgentTextIds.IsValid);
    }

    /// <summary>
    /// The IDs of the providers somebody chose for a role, those which count first at the beginning.
    /// </summary>
    /// <remarks>
    /// What the organization fixed for the role or its team leaves no other choice. Otherwise, the choice for the session
    /// comes first, then the one of the user, and last the preset of the organization. An entry for the role always counts
    /// before one for its team in the same table.
    /// </remarks>
    /// <param name="harnessId">The ID of the team.</param>
    /// <param name="roleId">The ID of the role.</param>
    /// <param name="sessionProviderId">The provider chosen for this role in a session, or null without one.</param>
    /// <param name="organizationTable">What the organization chose, see DataAgentMode.ProviderByRole.</param>
    /// <param name="isOrganizationTableLocked">Whether the organization fixed its entries rather than preset them.</param>
    /// <param name="userTable">What the user chose, see DataAgentMode.UserProviderByRole.</param>
    public static IReadOnlyList<string> CandidatesOf(AgentHarnessId harnessId, AgentRoleId roleId, string? sessionProviderId, IReadOnlyDictionary<string, string> organizationTable, bool isOrganizationTableLocked, IReadOnlyDictionary<string, string> userTable)
    {
        var ofTheOrganization = EntriesOf(harnessId, roleId, organizationTable);
        if (isOrganizationTableLocked && ofTheOrganization.Count > 0)
            return ofTheOrganization;

        List<string> candidates = [];
        if (!string.IsNullOrWhiteSpace(sessionProviderId))
            candidates.Add(sessionProviderId);

        candidates.AddRange(EntriesOf(harnessId, roleId, userTable));
        candidates.AddRange(ofTheOrganization);
        return candidates;
    }

    private static List<string> EntriesOf(AgentHarnessId harnessId, AgentRoleId roleId, IReadOnlyDictionary<string, string> table)
    {
        List<string> entries = [];
        foreach (var key in (string[])[KeyOf(harnessId, roleId), harnessId.Value])
            if (table.TryGetValue(key, out var providerId) && !string.IsNullOrWhiteSpace(providerId))
                entries.Add(providerId);

        return entries;
    }
}