using System.Text.Json;
using System.Text.Json.Nodes;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// One difference between a tool plugin and the version of it the user consented to.
/// </summary>
/// <param name="Area">The part of the plugin.</param>
/// <param name="Kind">How the part differs.</param>
/// <param name="Name">The name of the part: a namespace, a key, or the path of a file.</param>
public sealed record ToolPluginChange(ToolPluginChangeArea Area, ToolPluginChangeKind Kind, string Name)
{
    /// <summary>
    /// Finds everything which differs from the version the user consented to.
    /// </summary>
    /// <remarks>
    /// Of the former version, only hashes are kept, so the result says which tool or collection is
    /// another one now, but not how it was before.
    /// </remarks>
    /// <param name="consent">What the user consented to.</param>
    /// <param name="plugin">The plugin as it is now.</param>
    /// <returns>The differences, by area, and by name within an area.</returns>
    public static IReadOnlyList<ToolPluginChange> Between(ToolPluginConsent consent, PluginTools plugin)
    {
        var current = ToolPluginConsent.To(plugin, consent.ConsentedAtUtc);
        var changes = new List<ToolPluginChange>();
        if (!string.Equals(consent.Namespace, current.Namespace, StringComparison.Ordinal))
            changes.Add(new ToolPluginChange(ToolPluginChangeArea.NAMESPACE, ToolPluginChangeKind.CHANGED, current.Namespace));

        changes.AddRange(Compare(ToolPluginChangeArea.PERMISSION, ReadPermissions(consent.PermissionsJson), ReadPermissions(current.PermissionsJson)));
        changes.AddRange(Compare(ToolPluginChangeArea.CONNECTION, consent.ConnectionHashes, current.ConnectionHashes));
        changes.AddRange(Compare(ToolPluginChangeArea.COLLECTION, consent.CollectionHashes, current.CollectionHashes));
        changes.AddRange(Compare(ToolPluginChangeArea.TOOL, consent.ToolHashes, current.ToolHashes));
        changes.AddRange(Compare(ToolPluginChangeArea.FILE, consent.FileHashes, current.FileHashes));
        return changes;
    }

    private static IEnumerable<ToolPluginChange> Compare(ToolPluginChangeArea area, IReadOnlyDictionary<string, string> before, IReadOnlyDictionary<string, string> now)
    {
        foreach (var name in before.Keys.Union(now.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var wasThere = before.TryGetValue(name, out var valueBefore);
            var isThere = now.TryGetValue(name, out var valueNow);
            if (!wasThere)
                yield return new ToolPluginChange(area, ToolPluginChangeKind.ADDED, name);
            else if (!isThere)
                yield return new ToolPluginChange(area, ToolPluginChangeKind.REMOVED, name);
            else if (!string.Equals(valueBefore, valueNow, StringComparison.Ordinal))
                yield return new ToolPluginChange(area, ToolPluginChangeKind.CHANGED, name);
        }
    }

    /// <summary>
    /// Reads each permission as its JSON, by its key.
    /// </summary>
    /// <remarks>
    /// The settings may hold anything, e.g., after somebody edited them. A text which is no list of
    /// permissions counts as none, so that every permission shows up as new instead of going unnoticed.
    /// </remarks>
    private static Dictionary<string, string> ReadPermissions(string permissionsJson)
    {
        try
        {
            return JsonNode.Parse(permissionsJson) is JsonObject permissions
                ? permissions.ToDictionary(permission => permission.Key, permission => permission.Value?.ToJsonString() ?? string.Empty, StringComparer.Ordinal)
                : [];
        }
        catch (Exception e) when (e is JsonException or ArgumentException)
        {
            return [];
        }
    }
}