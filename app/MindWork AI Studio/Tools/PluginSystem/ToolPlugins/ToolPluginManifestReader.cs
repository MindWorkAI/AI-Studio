using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.ToolCallingSystem;

using Lua;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Reads what a tool plugin declares beyond the fields every plugin has: NAMESPACE, CONNECTIONS,
/// PERMISSIONS, COLLECTIONS, and TOOLS.
/// </summary>
/// <remarks>
/// The reader reports every mistake it finds, not only the first one, so that an author fixes a
/// plugin in one go. It reads the tables as data and calls no function of the plugin: the top-level
/// code of a tool plugin has run once already, without any capability, and the function Execute of
/// a tool runs only when a call does. A permission is read by the capability of its kind, see
/// IToolPluginCapability.<br/><br/>
/// The keys of the tables become parts of names: of tools and collections, of settings, and of the
/// keys in the keyring. That is why they follow one strict pattern, which keeps every combined name
/// unambiguous, see PrefixedToolNames.
/// </remarks>
internal static partial class ToolPluginManifestReader
{
    private const string NAMESPACE = "NAMESPACE";
    private const string CONNECTIONS = "CONNECTIONS";
    private const string PERMISSIONS = "PERMISSIONS";
    private const string COLLECTIONS = "COLLECTIONS";
    private const string TOOLS = "TOOLS";

    private const string FIELD_TITLE = "Title";
    private const string FIELD_NAME = "Name";
    private const string FIELD_DESCRIPTION = "Description";
    private const string FIELD_DESCRIPTION_FOR_LLM = "DescriptionForLLM";
    private const string FIELD_CONFIRMATION = "Confirmation";
    private const string FIELD_EFFECT = "Effect";
    private const string FIELD_USES = "Uses";
    private const string FIELD_TIMEOUT_SECONDS = "TimeoutSeconds";
    private const string FIELD_PARAMETERS = "Parameters";
    private const string FIELD_EXECUTE = "Execute";
    private const string FIELD_SYSTEM_PROMPT = "SystemPrompt";
    private const string FIELD_MINIMUM_CONFIDENCE = "MinimumConfidence";
    private const string FIELD_DATA_SECURITY = "DataSecurity";
    private const string FIELD_TOOLS = "Tools";
    private const string FIELD_FIELDS = "Fields";
    private const string FIELD_SECRET = "Secret";
    private const string FIELD_REQUIRED = "Required";
    private const string FIELD_KIND = "Kind";

    private static readonly string[] TOOL_FIELDS = [FIELD_TITLE, FIELD_DESCRIPTION, FIELD_DESCRIPTION_FOR_LLM, FIELD_CONFIRMATION, FIELD_EFFECT, FIELD_USES, FIELD_TIMEOUT_SECONDS, FIELD_PARAMETERS, FIELD_EXECUTE];

    private static readonly string[] COLLECTION_FIELDS = [FIELD_NAME, FIELD_DESCRIPTION, FIELD_DESCRIPTION_FOR_LLM, FIELD_SYSTEM_PROMPT, FIELD_MINIMUM_CONFIDENCE, FIELD_DATA_SECURITY, FIELD_TOOLS];

    private static readonly string[] CONNECTION_FIELDS = [FIELD_NAME, FIELD_FIELDS];

    private static readonly string[] CONNECTION_FIELD_FIELDS = [FIELD_TITLE, FIELD_SECRET, FIELD_REQUIRED];

    /// <summary>
    /// The minimum confidences a collection may state. UNKNOWN describes a provider, never a requirement.
    /// </summary>
    private static readonly ConfidenceLevel[] MINIMUM_CONFIDENCES = [ConfidenceLevel.NONE, ConfidenceLevel.UNTRUSTED, ConfidenceLevel.VERY_LOW, ConfidenceLevel.LOW, ConfidenceLevel.MODERATE, ConfidenceLevel.MEDIUM, ConfidenceLevel.HIGH];

    /// <summary>
    /// The data securities a collection may state. A collection which states its security does not leave it unspecified.
    /// </summary>
    private static readonly DataSourceSecurity[] DATA_SECURITIES = [DataSourceSecurity.ALLOW_ANY, DataSourceSecurity.SELF_HOSTED];

    private static readonly ToolEffect[] EFFECTS = [ToolEffect.READ, ToolEffect.WRITE];

    /// <summary>
    /// Reads the manifest of a tool plugin.
    /// </summary>
    /// <param name="environment">The global table of the plugin, after its code ran.</param>
    /// <param name="getCapabilities">Returns the capabilities of the host. Asked only when the plugin declares permissions.</param>
    /// <param name="issues">Collects the issues.</param>
    /// <returns>The manifest, as far as it could be read. It counts only when there was no issue.</returns>
    public static ToolPluginManifest Read(LuaTable environment, Func<ToolPluginCapabilities> getCapabilities, ICollection<string> issues)
    {
        var pluginNamespace = ReadNamespace(environment[NAMESPACE], issues);
        var connections = ReadConnections(environment[CONNECTIONS], issues);
        var permissions = new List<ToolPluginPermission>();
        var permissionsJson = new JsonObject();
        var permissionKeys = ReadPermissions(environment[PERMISSIONS], connections, getCapabilities, permissions, permissionsJson, issues);
        var tools = ReadTools(environment[TOOLS], pluginNamespace, permissionKeys, issues);
        var collections = ReadCollections(environment[COLLECTIONS], pluginNamespace, tools, issues);

        foreach (var key in tools.Keys.Intersect(collections.Select(collection => collection.Key), StringComparer.Ordinal))
            issues.Add(ToolPluginIssues.SharedName(key));

        return new ToolPluginManifest(pluginNamespace, connections, permissions, collections, AssignCollections(tools, collections, issues))
        {
            PermissionsJson = permissionsJson.ToJsonString(),
        };
    }

    private static string ReadNamespace(LuaValue value, ICollection<string> issues)
    {
        if (!ToolPluginLuaValues.TryReadText(value, out var pluginNamespace))
        {
            issues.Add(ToolPluginIssues.RequiredText(NAMESPACE));
            return string.Empty;
        }

        if (!NamespacePattern().IsMatch(pluginNamespace))
        {
            issues.Add(ToolPluginIssues.InvalidNamespace(pluginNamespace));
            return string.Empty;
        }

        return pluginNamespace;
    }

    private static List<ToolPluginConnection> ReadConnections(LuaValue value, ICollection<string> issues)
    {
        if (value.Type is LuaValueType.Nil)
            return [];

        if (!ToolPluginLuaValues.TryReadTable(value, out var table))
        {
            issues.Add(ToolPluginIssues.OptionalTable(CONNECTIONS));
            return [];
        }

        var connections = new List<ToolPluginConnection>();
        foreach (var (key, connectionTable) in ReadEntries(table, CONNECTIONS, issues))
        {
            var path = $"{CONNECTIONS}.{key}";
            CheckFields(connectionTable, path, CONNECTION_FIELDS, issues);
            var name = ReadRequiredText(connectionTable, path, FIELD_NAME, issues);

            var fields = new List<ToolPluginConnectionField>();
            var fieldsPath = $"{path}.{FIELD_FIELDS}";
            if (ToolPluginLuaValues.TryReadTable(connectionTable[FIELD_FIELDS], out var fieldsTable))
            {
                foreach (var (fieldKey, fieldTable) in ReadEntries(fieldsTable, fieldsPath, issues))
                {
                    var fieldPath = $"{fieldsPath}.{fieldKey}";
                    CheckFields(fieldTable, fieldPath, CONNECTION_FIELD_FIELDS, issues);
                    var title = ReadRequiredText(fieldTable, fieldPath, FIELD_TITLE, issues);
                    var isSecret = ReadOptionalBoolean(fieldTable, fieldPath, FIELD_SECRET, issues);
                    var isRequired = ReadOptionalBoolean(fieldTable, fieldPath, FIELD_REQUIRED, issues);
                    fields.Add(new ToolPluginConnectionField(fieldKey, $"{key}.{fieldKey}", title, isSecret, isRequired));
                }
            }
            else
                issues.Add(ToolPluginIssues.RequiredTable(fieldsPath));

            connections.Add(new ToolPluginConnection(key, name, fields));
        }

        return connections;
    }

    /// <summary>
    /// Reads the permissions, each with the capability of its kind.
    /// </summary>
    /// <param name="value">The value of the table PERMISSIONS.</param>
    /// <param name="connections">The connections of the plugin, which a permission may name.</param>
    /// <param name="getCapabilities">Returns the capabilities of the host.</param>
    /// <param name="permissions">Collects the permissions.</param>
    /// <param name="permissionsJson">Collects the permissions as the plugin wrote them, sorted by their keys.</param>
    /// <param name="issues">Collects the issues.</param>
    /// <returns>
    /// The keys of all declared permissions, which the tools may name in Uses. A permission which could not
    /// be read is among them, so that its own issue is the only one.
    /// </returns>
    private static HashSet<string> ReadPermissions(LuaValue value, List<ToolPluginConnection> connections, Func<ToolPluginCapabilities> getCapabilities, List<ToolPluginPermission> permissions, JsonObject permissionsJson, ICollection<string> issues)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        if (value.Type is LuaValueType.Nil)
            return keys;

        if (!ToolPluginLuaValues.TryReadTable(value, out var table))
        {
            issues.Add(ToolPluginIssues.OptionalTable(PERMISSIONS));
            return keys;
        }

        var capabilities = getCapabilities();
        foreach (var (key, permissionTable) in ReadEntries(table, PERMISSIONS, issues))
        {
            keys.Add(key);
            if (!ToolPluginLuaValues.TryReadText(permissionTable[FIELD_KIND], out var kind) || string.IsNullOrWhiteSpace(kind))
            {
                issues.Add(ToolPluginIssues.RequiredText($"{PERMISSIONS}.{key}.{FIELD_KIND}"));
                continue;
            }

            if (!capabilities.TryGet(kind, out var capability))
            {
                issues.Add(ToolPluginIssues.UnknownKind(key, kind));
                continue;
            }

            if (!capability.TryParsePermission(key, permissionTable, out var permission, out var issue))
            {
                issues.Add(issue);
                continue;
            }

            if (permission.ConnectionKey is { } connectionKey && connections.All(connection => !connection.Key.Equals(connectionKey, StringComparison.Ordinal)))
            {
                issues.Add(ToolPluginIssues.UnknownConnection(key, connectionKey));
                continue;
            }

            if (!TryConvertPermission(permissionTable, key, out var permissionJson))
            {
                issues.Add(ToolPluginIssues.PermissionIsNoData(key));
                continue;
            }

            permissions.Add(permission);
            permissionsJson[key] = permissionJson;
        }

        return keys;
    }

    /// <summary>
    /// Converts a permission into JSON, as the plugin wrote it.
    /// </summary>
    /// <returns>False when the permission holds something which is no data, such as a function.</returns>
    private static bool TryConvertPermission(LuaTable permissionTable, string key, out JsonNode? json)
    {
        try
        {
            json = ToolPluginLuaJson.FromLua(permissionTable, $"{PERMISSIONS}.{key}", SecretRedactor.NONE);
            return true;
        }
        catch (ToolPluginExecutionException)
        {
            json = null;
            return false;
        }
    }

    /// <summary>
    /// Reads the tools, each without its collection yet.
    /// </summary>
    private static SortedDictionary<string, ToolPluginTool> ReadTools(LuaValue value, string pluginNamespace, HashSet<string> permissionKeys, ICollection<string> issues)
    {
        var tools = new SortedDictionary<string, ToolPluginTool>(StringComparer.Ordinal);
        if (!ToolPluginLuaValues.TryReadTable(value, out var table))
        {
            issues.Add(ToolPluginIssues.RequiredTable(TOOLS));
            return tools;
        }

        if (ToolPluginLuaValues.Entries(table).Count is 0)
        {
            issues.Add(ToolPluginIssues.NoTools());
            return tools;
        }

        foreach (var (key, toolTable) in ReadEntries(table, TOOLS, issues))
        {
            var path = $"{TOOLS}.{key}";
            CheckFields(toolTable, path, TOOL_FIELDS, issues);
            CheckCombinedName(TOOLS, key, pluginNamespace, issues);

            var title = ReadRequiredText(toolTable, path, FIELD_TITLE, issues);
            var description = ReadRequiredText(toolTable, path, FIELD_DESCRIPTION, issues);
            var descriptionForLLM = ReadRequiredText(toolTable, path, FIELD_DESCRIPTION_FOR_LLM, issues);
            var effect = ReadEffect(toolTable, path, issues);
            var uses = ReadUses(toolTable, path, key, permissionKeys, issues);
            var timeout = ReadTimeout(toolTable, path, issues);
            var issueCountBeforeParameters = issues.Count;
            var parameters = ToolPluginParameterSchemaReader.Read(toolTable[FIELD_PARAMETERS], $"{path}.{FIELD_PARAMETERS}", issues);
            var confirmation = ToolPluginConfirmationReader.Read(toolTable[FIELD_CONFIRMATION], $"{path}.{FIELD_CONFIRMATION}", parameters, issues.Count == issueCountBeforeParameters, issues);
            if (!toolTable[FIELD_EXECUTE].TryRead<LuaFunction>(out _))
                issues.Add(ToolPluginIssues.NoExecute($"{path}.{FIELD_EXECUTE}"));

            tools[key] = new ToolPluginTool(key, PrefixedToolNames.Combine(pluginNamespace, key), string.Empty, title, description, descriptionForLLM, confirmation, effect, uses, timeout, parameters);
        }

        return tools;
    }

    private static List<ToolPluginCollection> ReadCollections(LuaValue value, string pluginNamespace, SortedDictionary<string, ToolPluginTool> tools, ICollection<string> issues)
    {
        if (!ToolPluginLuaValues.TryReadTable(value, out var table))
        {
            issues.Add(ToolPluginIssues.RequiredTable(COLLECTIONS));
            return [];
        }

        var collections = new List<ToolPluginCollection>();
        foreach (var (key, collectionTable) in ReadEntries(table, COLLECTIONS, issues))
        {
            var path = $"{COLLECTIONS}.{key}";
            CheckFields(collectionTable, path, COLLECTION_FIELDS, issues);
            CheckCombinedName(COLLECTIONS, key, pluginNamespace, issues);

            var name = ReadRequiredText(collectionTable, path, FIELD_NAME, issues);
            var description = ReadRequiredText(collectionTable, path, FIELD_DESCRIPTION, issues);
            var descriptionForLLM = ReadRequiredText(collectionTable, path, FIELD_DESCRIPTION_FOR_LLM, issues);
            var systemPrompt = ReadOptionalText(collectionTable, path, FIELD_SYSTEM_PROMPT, issues);
            var toolKeys = ReadCollectionTools(collectionTable, path, key, tools, issues);

            var minimumConfidenceValue = collectionTable[FIELD_MINIMUM_CONFIDENCE];
            var dataSecurityValue = collectionTable[FIELD_DATA_SECURITY];
            var minimumConfidence = ReadOptionalEnum(minimumConfidenceValue, $"{path}.{FIELD_MINIMUM_CONFIDENCE}", MINIMUM_CONFIDENCES, issues);
            var dataSecurity = ReadOptionalEnum(dataSecurityValue, $"{path}.{FIELD_DATA_SECURITY}", DATA_SECURITIES, issues);

            //
            // A collection which reaches beyond Lua has to state both. The host assumes neither,
            // since any assumption would decide on behalf of the author which providers may see
            // the data:
            //
            var usesPermissions = toolKeys.Any(toolKey => tools[toolKey].Uses.Count > 0);
            if (usesPermissions && minimumConfidenceValue.Type is LuaValueType.Nil)
                issues.Add(ToolPluginIssues.CollectionNeedsField(key, FIELD_MINIMUM_CONFIDENCE, MINIMUM_CONFIDENCES.Select(level => level.ToString())));

            if (usesPermissions && dataSecurityValue.Type is LuaValueType.Nil)
                issues.Add(ToolPluginIssues.CollectionNeedsField(key, FIELD_DATA_SECURITY, DATA_SECURITIES.Select(security => security.ToString())));

            collections.Add(new ToolPluginCollection(key, PrefixedToolNames.Combine(pluginNamespace, key), name, description, descriptionForLLM, systemPrompt, minimumConfidence, dataSecurity, toolKeys));
        }

        return collections;
    }

    /// <summary>
    /// Reads the keys of the tools of a collection.
    /// </summary>
    /// <returns>The keys of the declared tools the collection lists, each once, in the order of the list.</returns>
    private static List<string> ReadCollectionTools(LuaTable collectionTable, string path, string collectionKey, SortedDictionary<string, ToolPluginTool> tools, ICollection<string> issues)
    {
        var toolsPath = $"{path}.{FIELD_TOOLS}";
        if (!ToolPluginLuaValues.TryReadTextList(collectionTable[FIELD_TOOLS], out var listedKeys))
        {
            issues.Add(ToolPluginIssues.RequiredList(toolsPath));
            return [];
        }

        if (listedKeys.Count is 0)
        {
            issues.Add(ToolPluginIssues.EmptyCollection(collectionKey));
            return [];
        }

        var toolKeys = new List<string>();
        foreach (var toolKey in listedKeys)
        {
            if (!tools.ContainsKey(toolKey))
                issues.Add(ToolPluginIssues.UnknownTool(collectionKey, toolKey));
            else if (toolKeys.Contains(toolKey, StringComparer.Ordinal))
                issues.Add(ToolPluginIssues.DuplicateEntry(toolsPath, toolKey));
            else
                toolKeys.Add(toolKey);
        }

        return toolKeys;
    }

    /// <summary>
    /// Gives each tool its collection, and reports each tool which belongs to none or to several.
    /// </summary>
    private static List<ToolPluginTool> AssignCollections(SortedDictionary<string, ToolPluginTool> tools, List<ToolPluginCollection> collections, ICollection<string> issues)
    {
        var collectionKeysByToolKey = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var collection in collections)
        {
            foreach (var toolKey in collection.ToolKeys)
            {
                if (collectionKeysByToolKey.TryGetValue(toolKey, out var firstCollectionKey))
                    issues.Add(ToolPluginIssues.ToolInTwoCollections(toolKey, firstCollectionKey, collection.Key));
                else
                    collectionKeysByToolKey[toolKey] = collection.Key;
            }
        }

        var assignedTools = new List<ToolPluginTool>(tools.Count);
        foreach (var (key, tool) in tools)
        {
            if (collectionKeysByToolKey.TryGetValue(key, out var collectionKey))
                assignedTools.Add(tool with { CollectionKey = collectionKey });
            else
                issues.Add(ToolPluginIssues.ToolWithoutCollection(key));
        }

        return assignedTools;
    }

    private static ToolEffect ReadEffect(LuaTable toolTable, string path, ICollection<string> issues)
    {
        var effectPath = $"{path}.{FIELD_EFFECT}";
        if (!ToolPluginLuaValues.TryReadText(toolTable[FIELD_EFFECT], out var effectName))
        {
            issues.Add(ToolPluginIssues.RequiredText(effectPath));
            return ToolEffect.READ;
        }

        foreach (var effect in EFFECTS)
        {
            if (effect.ToString().Equals(effectName, StringComparison.Ordinal))
                return effect;
        }

        issues.Add(ToolPluginIssues.InvalidValue(effectPath, effectName, EFFECTS.Select(effect => effect.ToString())));
        return ToolEffect.READ;
    }

    private static List<string> ReadUses(LuaTable toolTable, string path, string toolKey, HashSet<string> permissionKeys, ICollection<string> issues)
    {
        var usesPath = $"{path}.{FIELD_USES}";
        var value = toolTable[FIELD_USES];
        if (value.Type is LuaValueType.Nil)
            return [];

        if (!ToolPluginLuaValues.TryReadTextList(value, out var listedKeys))
        {
            issues.Add(ToolPluginIssues.OptionalList(usesPath));
            return [];
        }

        var uses = new List<string>();
        foreach (var permissionKey in listedKeys)
        {
            if (!permissionKeys.Contains(permissionKey))
                issues.Add(ToolPluginIssues.UnknownPermission(toolKey, permissionKey));
            else if (uses.Contains(permissionKey, StringComparer.Ordinal))
                issues.Add(ToolPluginIssues.DuplicateEntry(usesPath, permissionKey));
            else
                uses.Add(permissionKey);
        }

        return uses;
    }

    /// <summary>
    /// Reads how long a call of a tool may take, shortened to what the host allows at most.
    /// </summary>
    private static TimeSpan ReadTimeout(LuaTable toolTable, string path, ICollection<string> issues)
    {
        var value = toolTable[FIELD_TIMEOUT_SECONDS];
        if (value.Type is LuaValueType.Nil)
            return ToolPluginLimits.DEFAULT_TIMEOUT;

        if (!ToolPluginLuaValues.TryReadNumber(value, out var seconds) || seconds <= 0)
        {
            issues.Add(ToolPluginIssues.InvalidTimeout($"{path}.{FIELD_TIMEOUT_SECONDS}", ToolPluginLuaValues.Describe(value), ToolPluginLimits.DEFAULT_TIMEOUT.TotalSeconds));
            return ToolPluginLimits.DEFAULT_TIMEOUT;
        }

        return TimeSpan.FromSeconds(Math.Min(seconds, ToolPluginLimits.MAXIMUM_TIMEOUT.TotalSeconds));
    }

    /// <summary>
    /// Reads the entries of a table whose keys name things, such as the tools in TOOLS.
    /// </summary>
    /// <returns>The entries whose key is valid and whose value is a table, sorted by their keys.</returns>
    private static SortedDictionary<string, LuaTable> ReadEntries(LuaTable table, string path, ICollection<string> issues)
    {
        var entries = new SortedDictionary<string, LuaTable>(StringComparer.Ordinal);
        foreach (var (key, value) in ToolPluginLuaValues.Entries(table))
        {
            if (!ToolPluginLuaValues.TryReadText(key, out var name) || !IsValidKey(name))
            {
                issues.Add(ToolPluginIssues.InvalidKey(path, ToolPluginLuaValues.Describe(key)));
                continue;
            }

            if (!ToolPluginLuaValues.TryReadTable(value, out var entryTable))
            {
                issues.Add(ToolPluginIssues.RequiredTable($"{path}.{name}"));
                continue;
            }

            entries[name] = entryTable;
        }

        return entries;
    }

    /// <summary>
    /// Reports each field of a table which tool plugins do not know, such as a mistyped one.
    /// </summary>
    private static void CheckFields(LuaTable table, string path, string[] knownFields, ICollection<string> issues)
    {
        foreach (var (key, _) in ToolPluginLuaValues.Entries(table))
        {
            if (!ToolPluginLuaValues.TryReadText(key, out var field) || !knownFields.Contains(field, StringComparer.Ordinal))
                issues.Add(ToolPluginIssues.UnknownField(path, ToolPluginLuaValues.Describe(key), knownFields));
        }
    }

    /// <summary>
    /// Reports a key which makes the combined name of a tool or collection too long.
    /// </summary>
    private static void CheckCombinedName(string path, string key, string pluginNamespace, ICollection<string> issues)
    {
        // Without a valid namespace, its issue says all there is to say:
        if (string.IsNullOrEmpty(pluginNamespace) || PrefixedToolNames.IsValid(pluginNamespace, key))
            return;

        issues.Add(ToolPluginIssues.NameTooLong(path, key, PrefixedToolNames.Combine(pluginNamespace, key), PrefixedToolNames.MaxNameLength(pluginNamespace)));
    }

    private static string ReadRequiredText(LuaTable table, string path, string field, ICollection<string> issues)
    {
        if (ToolPluginLuaValues.TryReadText(table[field], out var text) && !string.IsNullOrWhiteSpace(text))
            return text;

        issues.Add(ToolPluginIssues.RequiredText($"{path}.{field}"));
        return string.Empty;
    }

    private static string ReadOptionalText(LuaTable table, string path, string field, ICollection<string> issues)
    {
        var value = table[field];
        if (value.Type is LuaValueType.Nil)
            return string.Empty;

        if (ToolPluginLuaValues.TryReadText(value, out var text))
            return text;

        issues.Add(ToolPluginIssues.OptionalText($"{path}.{field}"));
        return string.Empty;
    }

    private static bool ReadOptionalBoolean(LuaTable table, string path, string field, ICollection<string> issues)
    {
        var value = table[field];
        if (value.Type is LuaValueType.Nil)
            return false;

        if (ToolPluginLuaValues.TryReadBoolean(value, out var flag))
            return flag;

        issues.Add(ToolPluginIssues.Boolean($"{path}.{field}"));
        return false;
    }

    /// <summary>
    /// Reads the name of an enum member out of the given ones.
    /// </summary>
    /// <returns>The member, or null when the field is missing or invalid.</returns>
    private static TEnum? ReadOptionalEnum<TEnum>(LuaValue value, string path, TEnum[] validValues, ICollection<string> issues) where TEnum : struct, Enum
    {
        if (value.Type is LuaValueType.Nil)
            return null;

        if (!ToolPluginLuaValues.TryReadText(value, out var name))
        {
            issues.Add(ToolPluginIssues.OptionalText(path));
            return null;
        }

        foreach (var validValue in validValues)
        {
            if (validValue.ToString().Equals(name, StringComparison.Ordinal))
                return validValue;
        }

        issues.Add(ToolPluginIssues.InvalidValue(path, name, validValues.Select(validValue => validValue.ToString())));
        return null;
    }

    private static bool IsValidKey(string key) => key.Length <= ToolPluginLimits.MAX_KEY_LENGTH && !key.Contains(PrefixedToolNames.SEPARATOR, StringComparison.Ordinal) && KeyPattern().IsMatch(key);

    [GeneratedRegex(@"^[a-z][a-z0-9_]{1,15}\z")]
    private static partial Regex NamespacePattern();

    [GeneratedRegex(@"^[a-z][a-z0-9_]*\z")]
    private static partial Regex KeyPattern();
}