using AIStudio.Settings;
using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Decides whether a tool collection requires confirmation, from what the organization and the user chose.
/// </summary>
/// <remarks>
/// The organization may fix single collections, preset them, or say nothing; the user decides the rest in the
/// settings of each tool, see DataTools.ToolApprovalByToolId and DataTools.UserToolApprovalByToolId. Both tables
/// name a collection by its ID or by the ID of one of its tools, see ToolRegistry.GetCollectionId. Pure functions,
/// so that the order of who decides can be tested without a registry; ToolRegistry.GetApprovalNeedResolution hands
/// in the tables and the default.
/// </remarks>
public static class ToolApprovalNeeds
{
    /// <summary>
    /// Reads the name of a ToolApprovalNeed, as a configuration plugin or the settings store it.
    /// </summary>
    /// <param name="name">The name, in any case.</param>
    /// <param name="need">The need it names.</param>
    /// <returns>True when the name is one of ToolApprovalNeed.</returns>
    public static bool TryParse(string? name, out ToolApprovalNeed need) => ToolApprovalNeed.TryParseName(name, out need);

    /// <summary>
    /// Whether a collection requires confirmation, and who decided it.
    /// </summary>
    /// <remarks>
    /// The organization's fixed entry comes first, then the choice of the user, then the organization's preset, and
    /// last the default from the kind of outbound data. When several IDs of the collection carry an entry in the same
    /// table, REQUIRED wins: whoever names one tool of a collection must not find it outvoted by the entry of another
    /// one. An entry which is no need at all counts as REQUIRED as well, whether the organization mistyped it or a
    /// newer version stored it for the user.
    /// </remarks>
    /// <param name="settingsIds">The IDs which stand for the collection: its own, then those of its tools.</param>
    /// <param name="organizationTable">What the organization decided, see DataTools.ToolApprovalByToolId.</param>
    /// <param name="isOrganizationTableLocked">Whether the organization fixed its entries rather than preset them.</param>
    /// <param name="userTable">What the user chose, see DataTools.UserToolApprovalByToolId.</param>
    /// <param name="defaultNeed">The need of the collection when nobody decided, see ToolRegistry.GetApprovalNeedResolution.</param>
    /// <returns>The need, and who decided it.</returns>
    public static ToolApprovalNeedResolution Resolve(IReadOnlyList<string> settingsIds, IReadOnlyDictionary<string, string> organizationTable, bool isOrganizationTableLocked, IReadOnlyDictionary<string, string> userTable, ToolApprovalNeed defaultNeed)
    {
        var organizationNeed = FindNeed(settingsIds, organizationTable);
        if (isOrganizationTableLocked && organizationNeed is { } fixedNeed)
            return new(fixedNeed, ToolApprovalNeedSource.ORGANIZATION);

        if (FindNeed(settingsIds, userTable) is { } userNeed)
            return new(userNeed, ToolApprovalNeedSource.USER);

        if (organizationNeed is { } presetNeed)
            return new(presetNeed, ToolApprovalNeedSource.ORGANIZATION_DEFAULT);

        return new(defaultNeed, ToolApprovalNeedSource.DEFAULT);
    }

    /// <summary>
    /// Stores what the user chose for a collection.
    /// </summary>
    /// <remarks>
    /// Stored under the ID of the collection. Entries under the IDs of its tools are removed, since any of them would
    /// count as well. A choice which equals what would apply without one is not stored at all, so that a later preset
    /// of the organization or a changed default reaches the collection again.
    /// </remarks>
    /// <param name="settingsIds">The IDs which stand for the collection: its own, then those of its tools.</param>
    /// <param name="need">What the user chose.</param>
    /// <param name="needWithoutUserChoice">What would apply without a choice of the user: the preset of the organization or the default.</param>
    /// <param name="userTable">The table of the user, see DataTools.UserToolApprovalByToolId.</param>
    public static void Store(IReadOnlyList<string> settingsIds, ToolApprovalNeed need, ToolApprovalNeed needWithoutUserChoice, IDictionary<string, string> userTable)
    {
        foreach (var settingsId in settingsIds)
            userTable.Remove(settingsId);

        if (need != needWithoutUserChoice)
            userTable[settingsIds[0]] = need.ToString();
    }

    private static ToolApprovalNeed? FindNeed(IReadOnlyList<string> settingsIds, IReadOnlyDictionary<string, string> table)
    {
        ToolApprovalNeed? foundNeed = null;
        foreach (var settingsId in settingsIds)
        {
            if (!table.TryGetValue(settingsId, out var name))
                continue;

            if (!TryParse(name, out var need) || need is ToolApprovalNeed.REQUIRED)
                return ToolApprovalNeed.REQUIRED;

            foundNeed = need;
        }

        return foundNeed;
    }
}