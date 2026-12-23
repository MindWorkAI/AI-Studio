using System.Globalization;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;

using Lua;

namespace AIStudio.Tools.PluginSystem;

/// <summary>
/// Reads and combines the approvals with which organizations vouch for plugins, for every type of plugin which knows them.
/// </summary>
/// <remarks>
/// Approvals are a managed setting with rules of their own: only a configuration plugin of an
/// organization may approve anything, and the approvals of several configuration plugins add up. So
/// they are not read by ManagedConfiguration.TryProcessConfiguration. Whatever changes here changes
/// for assistant plugins and tool plugins alike.
/// </remarks>
internal static class PluginApprovals
{
    /// <summary>
    /// The kind of plugin which assistant approvals are for, as the log names it.
    /// </summary>
    public const string ASSISTANT_PLUGIN_KIND = "assistant plugin";

    /// <summary>
    /// The kind of plugin which tool approvals are for, as the log names it.
    /// </summary>
    public const string TOOL_PLUGIN_KIND = "tool plugin";

    private static readonly ILogger LOG = Program.LOGGER_FACTORY.CreateLogger(nameof(PluginApprovals));

    /// <summary>
    /// Processes the approvals a configuration plugin declares.
    /// </summary>
    /// <param name="configMeta">The managed setting which keeps the approvals.</param>
    /// <param name="settingsTable">The table SETTINGS of the configuration plugin.</param>
    /// <param name="configPluginId">The ID of the configuration plugin.</param>
    /// <param name="configPluginPath">The directory of the configuration plugin, which decides whether it speaks for an organization.</param>
    /// <param name="pluginKind">What gets approved, for the log, such as 'assistant plugin'.</param>
    /// <param name="dryRun">When true, the approvals are only read, and nothing changes.</param>
    /// <typeparam name="TClass">The data class with the setting.</typeparam>
    /// <typeparam name="TApproval">The type of the approvals.</typeparam>
    public static void Process<TClass, TApproval>(ConfigMeta<TClass, IList<TApproval>> configMeta, LuaTable settingsTable, Guid configPluginId, string configPluginPath, string pluginKind, bool dryRun) where TApproval : class, IPluginApproval, new()
    {
        var successful = TryRead<TApproval>(settingsTable, configMeta.SettingName, configPluginId, pluginKind, out var configuredApprovals);
        if (dryRun)
            return;

        //
        // Only a configuration which speaks for an organization may approve plugins: one deployed by
        // a configuration server, or one staged in the test directory. An approval marks a plugin as
        // safe without any security audit and without the consent of the user, and the user interface
        // states that the organization approved it. No local configuration plugin may make that claim:
        // it would switch these checks off for arbitrary plugins while telling the user that their
        // organization vouched for them.
        //
        // We decide by the plugin path. The self-declared DEPLOYED_USING_CONFIG_SERVER field would
        // not do, because any plugin can set it to true.
        //
        if (!PluginFactory.IsOrganizationConfigurationPath(configPluginPath))
        {
            if (successful)
                LOG.LogWarning("The configuration plugin '{ConfigPluginId}' at '{PluginPath}' declares enterprise approvals of the kind '{PluginKind}', but your organization's IT did not deploy it. Ignoring these approvals: only configuration plugins from a configuration server or from the test directory may approve plugins.", configPluginId, configPluginPath, pluginKind);

            return;
        }

        if (successful && PluginFactory.IsEnterpriseTestConfigurationPath(configPluginPath))
            LOG.LogWarning("The test configuration plugin '{ConfigPluginId}' at '{PluginPath}' declares approvals of the kind '{PluginKind}'. These approvals are valid for this session only: AI Studio empties the test directory on every start.", configPluginId, configPluginPath, pluginKind);

        switch (successful)
        {
            case true:
                //
                // Approvals of several configuration plugins add up. An approval list is a pure
                // allowlist over hashes: not listing a plugin already means "not approved", so
                // replacing the list would only ever withdraw the approvals of another
                // configuration without expressing anything new.
                //
                configMeta.SetPluginContribution(configuredApprovals, configPluginId);

                // Merge into the stored list right away, so the approvals of this plugin take
                // effect immediately. PluginFactory.LoadAll recomputes the authoritative list once
                // every configuration plugin has contributed:
                configMeta.SetValue(Combine(configMeta.GetValue().Concat(configuredApprovals)));
                configMeta.LockConfiguration(configPluginId);
                break;

            case false when configMeta.IsLocked && configMeta.LockedByConfigPluginId == configPluginId:
                configMeta.RemovePluginContribution(configPluginId);
                configMeta.ResetLockedConfiguration();
                break;

            case false:
                configMeta.RemovePluginContribution(configPluginId);
                break;
        }
    }

    /// <summary>
    /// Recomputes the effective approvals from the contributions of all configuration plugins.
    /// </summary>
    /// <remarks>
    /// Every configuration plugin merges its own approvals into the stored list while it starts, but
    /// nothing there can withdraw the approvals of a plugin which was removed in the meantime. This
    /// method rebuilds the list from the remaining contributions and is therefore called once all
    /// configuration plugins have been started.
    /// </remarks>
    /// <param name="configMeta">The managed setting which keeps the approvals.</param>
    /// <param name="pluginKind">What gets approved, for the log, such as 'assistant plugin'.</param>
    /// <typeparam name="TClass">The data class with the setting.</typeparam>
    /// <typeparam name="TApproval">The type of the approvals.</typeparam>
    /// <returns>True when the effective approvals changed, otherwise false.</returns>
    public static bool Refresh<TClass, TApproval>(ConfigMeta<TClass, IList<TApproval>> configMeta, string pluginKind) where TApproval : class, IPluginApproval, new()
    {
        var effectiveApprovals = Combine(configMeta.PluginContributions.Values.SelectMany(contribution => contribution));

        // Compare by what an approval decides, so a different order alone does not rewrite the
        // settings on every start, while a changed activation does reach the user:
        var currentApprovals = configMeta.GetValue();
        if (HaveSameEffect(currentApprovals, effectiveApprovals))
            return false;

        LOG.LogInformation("The enterprise approvals of the kind '{PluginKind}' changed from {CurrentCount} to {EffectiveCount} entries, contributed by {ContributionCount} configuration plugin(s).", pluginKind, currentApprovals.Count, effectiveApprovals.Count, configMeta.PluginContributions.Count);
        configMeta.SetValue(effectiveApprovals);
        return true;
    }

    /// <summary>
    /// Brings a hash into the form in which approvals are compared: without white space around it, in uppercase.
    /// </summary>
    public static string NormalizeHash(string hash) => string.IsNullOrWhiteSpace(hash) ? string.Empty : hash.Trim().ToUpperInvariant();

    /// <summary>
    /// Finds the approval of a plugin by its hash.
    /// </summary>
    /// <param name="pluginHash">The hash of the plugin, in any form.</param>
    /// <param name="approvals">The approvals for plugins of its type.</param>
    /// <typeparam name="TApproval">The type of the approvals.</typeparam>
    /// <returns>The first approval of exactly this hash, or null when there is none or the hash is empty.</returns>
    public static TApproval? Find<TApproval>(string pluginHash, IEnumerable<TApproval> approvals) where TApproval : class, IPluginApproval
    {
        var normalizedHash = NormalizeHash(pluginHash);
        return normalizedHash.Length is 0
            ? null
            : approvals.FirstOrDefault(approval => string.Equals(NormalizeHash(approval.PluginHash), normalizedHash, StringComparison.Ordinal));
    }

    /// <summary>
    /// Reads the list of approvals a configuration plugin declares.
    /// </summary>
    /// <remarks>
    /// An entry is the hash alone, or a table with the hash and more. An entry which cannot be read
    /// is left out and reported in the log, and the others count.
    /// </remarks>
    /// <param name="settingsTable">The table SETTINGS of the configuration plugin.</param>
    /// <param name="settingName">The name of the setting.</param>
    /// <param name="configPluginId">The ID of the configuration plugin, for the log.</param>
    /// <param name="pluginKind">What gets approved, for the log.</param>
    /// <param name="approvals">The approvals, one per hash.</param>
    /// <typeparam name="TApproval">The type of the approvals.</typeparam>
    /// <returns>True when the plugin declares the list, even an empty one.</returns>
    internal static bool TryRead<TApproval>(LuaTable settingsTable, string settingName, Guid configPluginId, string pluginKind, out List<TApproval> approvals) where TApproval : class, IPluginApproval, new()
    {
        approvals = [];
        if (!settingsTable.TryGetValue(settingName, out var configuredLuaValue)
            || configuredLuaValue.Type is not LuaValueType.Table
            || !configuredLuaValue.TryRead<LuaTable>(out var approvalsTable))
            return false;

        var readApprovals = new List<TApproval>(approvalsTable.ArrayLength);
        for (var index = 1; index <= approvalsTable.ArrayLength; index++)
        {
            var entryValue = approvalsTable[index];
            if (entryValue.TryRead<string>(out var hashText))
            {
                var normalizedHash = NormalizeHash(hashText);
                if (!string.IsNullOrWhiteSpace(normalizedHash))
                    readApprovals.Add(new() { PluginHash = normalizedHash });
                else
                    LOG.LogWarning("The enterprise approval of the kind '{PluginKind}' at index {Index} contains an empty hash (config plugin id: {ConfigPluginId}).", pluginKind, index, configPluginId);

                continue;
            }

            if (!entryValue.TryRead<LuaTable>(out var entryTable))
            {
                LOG.LogWarning("The enterprise approval of the kind '{PluginKind}' at index {Index} is neither a string nor a table (config plugin id: {ConfigPluginId}).", pluginKind, index, configPluginId);
                continue;
            }

            if (TryReadEntry<TApproval>(index, entryTable, configPluginId, pluginKind, out var approval))
                readApprovals.Add(approval);
        }

        // A configuration may list the same hash more than once, e.g. once to describe the
        // plugin and once to activate it. Combine those before anything else sees them:
        approvals = Combine(readApprovals);
        return true;
    }

    /// <summary>
    /// Reduces approvals of several configuration plugins to one entry per plugin hash.
    /// </summary>
    /// <remarks>
    /// Approving the same plugin twice is normal: a base configuration approves it for the whole
    /// organization, and a department configuration lists it again to activate it. Keeping only the
    /// entry seen first would silently drop what the other one asked for, and the contributions
    /// carry no guaranteed order, so which one that is could differ from start to start.
    /// </remarks>
    /// <param name="approvals">The approvals of all configuration plugins, in any order.</param>
    /// <typeparam name="TApproval">The type of the approvals.</typeparam>
    /// <returns>One approval per hash, in the order the hashes were first seen.</returns>
    internal static List<TApproval> Combine<TApproval>(IEnumerable<TApproval> approvals) where TApproval : class, IPluginApproval, new()
    {
        var combined = new List<TApproval>();
        var positionByHash = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var approval in approvals)
        {
            if (positionByHash.TryGetValue(approval.PluginHash, out var position))
            {
                combined[position] = Merge(combined[position], approval);
                continue;
            }

            positionByHash[approval.PluginHash] = combined.Count;
            combined.Add(approval);
        }

        return combined;
    }

    /// <summary>
    /// Combines two approvals of the same plugin hash into a single one.
    /// </summary>
    /// <remarks>
    /// The two activation fields are combined in opposite directions on purpose. One configuration
    /// asking for the activation is enough to activate, because not asking for it says nothing
    /// against it. The freedom to switch the plugin off again, however, only survives when every
    /// configuration which does ask for the activation grants it: otherwise a department could take
    /// back a lock the organization deliberately set. An approval which does not ask for the
    /// activation at all expresses nothing about that freedom and is therefore not counted.<br/><br/>
    /// The result of these two fields does not depend on the order the approvals arrive in. For the
    /// descriptive fields, the first value which says anything wins, and the approval date is the
    /// earliest one given: the plugin has been approved since then.
    /// </remarks>
    /// <param name="first">The approval seen first.</param>
    /// <param name="second">The approval to combine it with.</param>
    /// <typeparam name="TApproval">The type of the approvals.</typeparam>
    /// <returns>The combined approval.</returns>
    private static TApproval Merge<TApproval>(TApproval first, TApproval second) where TApproval : class, IPluginApproval, new() => new()
    {
        PluginHash = first.PluginHash,
        DisplayName = string.IsNullOrWhiteSpace(first.DisplayName) ? second.DisplayName : first.DisplayName,
        Comment = string.IsNullOrWhiteSpace(first.Comment) ? second.Comment : first.Comment,
        ApprovedBy = string.IsNullOrWhiteSpace(first.ApprovedBy) ? second.ApprovedBy : first.ApprovedBy,
        ApprovedAtUtc = EarliestTime(first.ApprovedAtUtc, second.ApprovedAtUtc),

        Activate = first.Activate || second.Activate,
        AllowUserOverride = (first.Activate, second.Activate) switch
        {
            (true, true) => first.AllowUserOverride && second.AllowUserOverride,
            (true, false) => first.AllowUserOverride,
            (false, true) => second.AllowUserOverride,
            _ => false,
        },
    };

    private static DateTimeOffset? EarliestTime(DateTimeOffset? first, DateTimeOffset? second) => (first, second) switch
    {
        (null, _) => second,
        (_, null) => first,
        _ => first <= second ? first : second,
    };

    /// <summary>
    /// Checks whether two approval lists decide the same thing for every plugin.
    /// </summary>
    /// <remarks>
    /// This is what tells a rewrite of the settings apart from a mere reordering of the same
    /// approvals. Only the hash and the two activation fields are compared: the descriptive fields
    /// change nothing about what an approval does, and rewriting the settings because a comment was
    /// reworded would store the file on every start.
    /// </remarks>
    /// <param name="currentApprovals">The approvals currently stored in the settings.</param>
    /// <param name="effectiveApprovals">The approvals recomputed from the contributions.</param>
    /// <typeparam name="TApproval">The type of the approvals.</typeparam>
    /// <returns>True when both lists have the same effect, otherwise false.</returns>
    internal static bool HaveSameEffect<TApproval>(IList<TApproval> currentApprovals, IList<TApproval> effectiveApprovals) where TApproval : class, IPluginApproval
    {
        if (currentApprovals.Count != effectiveApprovals.Count)
            return false;

        var currentByHash = new Dictionary<string, TApproval>(StringComparer.Ordinal);
        foreach (var approval in currentApprovals)
            currentByHash[approval.PluginHash] = approval;

        foreach (var effectiveApproval in effectiveApprovals)
        {
            if (!currentByHash.TryGetValue(effectiveApproval.PluginHash, out var currentApproval))
                return false;

            if (currentApproval.Activate != effectiveApproval.Activate || currentApproval.AllowUserOverride != effectiveApproval.AllowUserOverride)
                return false;
        }

        return true;
    }

    private static bool TryReadEntry<TApproval>(int index, LuaTable table, Guid configPluginId, string pluginKind, out TApproval approval) where TApproval : class, IPluginApproval, new()
    {
        approval = new();

        if (!table.TryGetValue("PluginHash", out var pluginHashValue) || !pluginHashValue.TryRead<string>(out var pluginHash))
        {
            LOG.LogWarning("The enterprise approval of the kind '{PluginKind}' at index {Index} is missing a valid PluginHash (config plugin id: {ConfigPluginId}).", pluginKind, index, configPluginId);
            return false;
        }

        var normalizedHash = NormalizeHash(pluginHash);
        if (string.IsNullOrWhiteSpace(normalizedHash))
        {
            LOG.LogWarning("The enterprise approval of the kind '{PluginKind}' at index {Index} contains an empty PluginHash (config plugin id: {ConfigPluginId}).", pluginKind, index, configPluginId);
            return false;
        }

        var activate = TryReadOptionalBool(table, "Activate", index, configPluginId, pluginKind);
        var allowUserOverride = TryReadOptionalBool(table, "AllowUserOverride", index, configPluginId, pluginKind);
        if (allowUserOverride && !activate)
            LOG.LogWarning("The enterprise approval of the kind '{PluginKind}' at index {Index} allows the user to override an activation it never asks for. 'AllowUserOverride' has no effect without 'Activate' (config plugin id: {ConfigPluginId}).", pluginKind, index, configPluginId);

        approval = new()
        {
            PluginHash = normalizedHash,
            DisplayName = TryReadOptionalString(table, "DisplayName"),
            Comment = TryReadOptionalString(table, "Comment"),
            ApprovedBy = TryReadOptionalString(table, "ApprovedBy"),
            ApprovedAtUtc = TryReadOptionalTime(table, "ApprovedAtUtc", index, configPluginId, pluginKind),
            Activate = activate,
            AllowUserOverride = allowUserOverride,
        };
        return true;
    }

    private static string TryReadOptionalString(LuaTable table, string key)
    {
        return table.TryGetValue(key, out var value) && value.TryRead<string>(out var text)
            ? text
            : string.Empty;
    }

    private static bool TryReadOptionalBool(LuaTable table, string key, int index, Guid configPluginId, string pluginKind)
    {
        if (!table.TryGetValue(key, out var value))
            return false;

        if (value.TryRead<bool>(out var flag))
            return flag;

        LOG.LogWarning("The enterprise approval of the kind '{PluginKind}' at index {Index} contains an invalid {Key} value. Expected a boolean (config plugin id: {ConfigPluginId}).", pluginKind, index, key, configPluginId);
        return false;
    }

    private static DateTimeOffset? TryReadOptionalTime(LuaTable table, string key, int index, Guid configPluginId, string pluginKind)
    {
        if (!table.TryGetValue(key, out var value))
            return null;

        if (value.TryRead<string>(out var text) && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
            return parsed.ToUniversalTime();

        LOG.LogWarning("The enterprise approval of the kind '{PluginKind}' at index {Index} contains an invalid {Key} value (config plugin id: {ConfigPluginId}).", pluginKind, index, key, configPluginId);
        return null;
    }
}