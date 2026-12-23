using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using Lua;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Writes the JSON schema of the arguments of a tool from the Lua table its plugin declares.
/// </summary>
/// <remarks>
/// Lua knows tables only, so whether a table becomes a JSON object or a list follows from its
/// keyword: properties is an object, also when it is empty, while required and enum are lists.
/// Only the keywords a model needs to fill in the arguments are allowed, and every object refuses
/// additional properties, as the schemas of the tools of the app do.<br/><br/>
/// Strict mode is decided by the host, never by the plugin. The providers which bind the calls of a
/// model to its schema do not all accept limits of numbers and lengths, and the conversion into the
/// strict mode of OpenAI makes only the arguments of the top level optional. A schema with such a
/// limit, or with a nested object which leaves one of its properties optional, is therefore not
/// strict. The arguments a model passes are checked against the whole schema before a tool runs
/// anyway.
/// </remarks>
internal static partial class ToolPluginParameterSchemaReader
{
    private const string TYPE = "type";
    private const string DESCRIPTION = "description";
    private const string PROPERTIES = "properties";
    private const string REQUIRED = "required";
    private const string ITEMS = "items";
    private const string ENUM = "enum";
    private const string MINIMUM = "minimum";
    private const string MAXIMUM = "maximum";
    private const string MIN_LENGTH = "minLength";
    private const string MAX_LENGTH = "maxLength";
    private const string ADDITIONAL_PROPERTIES = "additionalProperties";

    /// <summary>
    /// The largest whole number a double, and thus JavaScript, holds exactly: 2^53.
    /// </summary>
    private const double MAX_SAFE_INTEGER = 9_007_199_254_740_992d;

    private const string TYPE_OBJECT = "object";
    private const string TYPE_ARRAY = "array";
    private const string TYPE_STRING = "string";
    private const string TYPE_NUMBER = "number";
    private const string TYPE_INTEGER = "integer";
    private const string TYPE_BOOLEAN = "boolean";

    private static readonly string[] KEYWORDS = [TYPE, DESCRIPTION, PROPERTIES, REQUIRED, ITEMS, ENUM, MINIMUM, MAXIMUM, MIN_LENGTH, MAX_LENGTH];

    private static readonly string[] TYPES = [TYPE_OBJECT, TYPE_ARRAY, TYPE_STRING, TYPE_NUMBER, TYPE_INTEGER, TYPE_BOOLEAN];

    /// <summary>
    /// Reads the field Parameters of a tool.
    /// </summary>
    /// <param name="value">The value of the field, nil for a tool without arguments.</param>
    /// <param name="path">Where the field is, for the issues.</param>
    /// <param name="issues">Collects the issues.</param>
    /// <returns>The schema; one without arguments when the field is missing or could not be read.</returns>
    public static ToolPluginParameterSchema Read(LuaValue value, string path, ICollection<string> issues)
    {
        if (value.Type is LuaValueType.Nil)
            return CreateEmptySchema();

        if (!ToolPluginLuaValues.TryReadTable(value, out var table))
        {
            issues.Add(ToolPluginIssues.OptionalTable(path));
            return CreateEmptySchema();
        }

        var reading = new SchemaReading(issues);
        var root = reading.ReadNode(table, path, 0);
        if (root is null)
            return CreateEmptySchema();

        if (root.Type is not TYPE_OBJECT)
        {
            issues.Add(ToolPluginIssues.ParametersNoObject(path, root.Type));
            return CreateEmptySchema();
        }

        return new ToolPluginParameterSchema(ToElement(root.Json), reading.IsStrict, root.PropertyNames, root.RequiredNames);
    }

    /// <summary>
    /// Rewrites every text of a schema which its author chose freely: the descriptions and the allowed texts of an enum.
    /// </summary>
    /// <remarks>
    /// The names of the properties are no such texts, since they follow a strict pattern. The texts come
    /// in the same order each time. Allowed texts which become the same are listed once, because some
    /// providers refuse a schema which repeats one.
    /// </remarks>
    /// <param name="schema">The schema.</param>
    /// <param name="rewrite">Returns the new text for a text.</param>
    /// <returns>The schema with the new texts, or the same schema when no text changed.</returns>
    public static ToolPluginParameterSchema RewriteTexts(ToolPluginParameterSchema schema, Func<string, string> rewrite)
    {
        if (JsonObject.Create(schema.Schema) is not { } root)
            return schema;

        return RewriteTexts(root, rewrite)
            ? schema with { Schema = ToElement(root) }
            : schema;
    }

    /// <returns>True when a text changed.</returns>
    private static bool RewriteTexts(JsonObject node, Func<string, string> rewrite)
    {
        var hasChanged = false;
        if (node[DESCRIPTION] is JsonValue descriptionValue && descriptionValue.TryGetValue<string>(out var description))
        {
            var newDescription = rewrite(description);
            if (!string.Equals(newDescription, description, StringComparison.Ordinal))
            {
                node[DESCRIPTION] = newDescription;
                hasChanged = true;
            }
        }

        if (node[ENUM] is JsonArray allowedValues && node[TYPE]?.GetValue<string>() is TYPE_STRING)
        {
            var allowedTexts = allowedValues.Select(value => value?.GetValue<string>() ?? string.Empty).ToList();
            var newTexts = allowedTexts.Select(rewrite).ToList();
            if (!newTexts.SequenceEqual(allowedTexts, StringComparer.Ordinal))
            {
                node[ENUM] = new JsonArray(newTexts.Distinct(StringComparer.Ordinal).Select(JsonNode? (text) => JsonValue.Create(text)).ToArray());
                hasChanged = true;
            }
        }

        if (node[PROPERTIES] is JsonObject properties)
            foreach (var property in properties.Select(entry => entry.Value).OfType<JsonObject>().ToList())
                hasChanged |= RewriteTexts(property, rewrite);

        if (node[ITEMS] is JsonObject items)
            hasChanged |= RewriteTexts(items, rewrite);

        return hasChanged;
    }

    private static ToolPluginParameterSchema CreateEmptySchema()
    {
        var schema = new JsonObject
        {
            [TYPE] = TYPE_OBJECT,
            [PROPERTIES] = new JsonObject(),
            [REQUIRED] = new JsonArray(),
            [ADDITIONAL_PROPERTIES] = false,
        };

        return new ToolPluginParameterSchema(ToElement(schema), true, [], []);
    }

    private static JsonElement ToElement(JsonObject schema)
    {
        using var document = JsonDocument.Parse(schema.ToJsonString());
        return document.RootElement.Clone();
    }

    /// <summary>
    /// Whether a keyword belongs to a type, e.g., items to an array.
    /// </summary>
    private static bool FitsType(string keyword, string type) => keyword switch
    {
        TYPE or DESCRIPTION => true,
        PROPERTIES or REQUIRED => type is TYPE_OBJECT,
        ITEMS => type is TYPE_ARRAY,
        ENUM => type is TYPE_STRING or TYPE_NUMBER or TYPE_INTEGER,
        MINIMUM or MAXIMUM => type is TYPE_NUMBER or TYPE_INTEGER,
        MIN_LENGTH or MAX_LENGTH => type is TYPE_STRING,

        _ => false,
    };

    private static bool IsValidPropertyName(string name) => name.Length <= ToolPluginLimits.MAX_KEY_LENGTH && PropertyNamePattern().IsMatch(name);

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*\z")]
    private static partial Regex PropertyNamePattern();

    /// <summary>
    /// One schema of the tree, read.
    /// </summary>
    /// <param name="Type">The type of the schema.</param>
    /// <param name="Json">The schema as JSON.</param>
    /// <param name="PropertyNames">For an object, the names of its properties, sorted.</param>
    /// <param name="RequiredNames">For an object, the names of its required properties, as listed.</param>
    private sealed record SchemaNode(string Type, JsonObject Json, IReadOnlyList<string> PropertyNames, IReadOnlyList<string> RequiredNames);

    /// <summary>
    /// Reads one schema with everything nested in it, and keeps track of whether all of it suits strict mode.
    /// </summary>
    private sealed class SchemaReading(ICollection<string> issues)
    {
        private readonly ICollection<string> issues = issues;

        /// <summary>
        /// Whether everything read so far suits strict mode.
        /// </summary>
        public bool IsStrict { get; private set; } = true;

        /// <summary>
        /// Reads one schema.
        /// </summary>
        /// <param name="table">The table of the schema.</param>
        /// <param name="path">Where the schema is, for the issues.</param>
        /// <param name="depth">How deeply the schema is nested, 0 for the parameters themselves.</param>
        /// <returns>The schema, or null when its type is missing or invalid.</returns>
        public SchemaNode? ReadNode(LuaTable table, string path, int depth)
        {
            if (depth > ToolPluginLimits.MAX_SCHEMA_DEPTH)
            {
                this.issues.Add(ToolPluginIssues.SchemaTooDeep(path));
                return null;
            }

            var keywords = new Dictionary<string, LuaValue>(StringComparer.Ordinal);
            foreach (var (key, value) in ToolPluginLuaValues.Entries(table))
            {
                if (!ToolPluginLuaValues.TryReadText(key, out var keyword) || !KEYWORDS.Contains(keyword, StringComparer.Ordinal))
                {
                    this.issues.Add(ToolPluginIssues.UnknownKeyword(path, ToolPluginLuaValues.Describe(key), KEYWORDS));
                    continue;
                }

                keywords[keyword] = value;
            }

            if (!keywords.TryGetValue(TYPE, out var typeValue) || !ToolPluginLuaValues.TryReadText(typeValue, out var type))
            {
                this.issues.Add(ToolPluginIssues.RequiredText($"{path}.{TYPE}"));
                return null;
            }

            if (!TYPES.Contains(type, StringComparer.Ordinal))
            {
                this.issues.Add(ToolPluginIssues.InvalidValue($"{path}.{TYPE}", type, TYPES));
                return null;
            }

            foreach (var keyword in keywords.Keys.Where(keyword => !FitsType(keyword, type)).Order(StringComparer.Ordinal))
                this.issues.Add(ToolPluginIssues.KeywordDoesNotFitType(path, keyword, type));

            var json = new JsonObject
            {
                [TYPE] = type,
            };

            if (keywords.TryGetValue(DESCRIPTION, out var descriptionValue))
            {
                if (ToolPluginLuaValues.TryReadText(descriptionValue, out var description))
                    json[DESCRIPTION] = description;
                else
                    this.issues.Add(ToolPluginIssues.OptionalText($"{path}.{DESCRIPTION}"));
            }

            switch (type)
            {
                case TYPE_OBJECT:
                    return this.ReadObject(keywords, json, path, depth);

                case TYPE_ARRAY:
                    this.ReadItems(keywords, json, path, depth);
                    break;

                case TYPE_STRING:
                    this.ReadEnum(keywords, json, path, type);
                    this.ReadLengths(keywords, json, path);
                    break;

                case TYPE_NUMBER or TYPE_INTEGER:
                    this.ReadEnum(keywords, json, path, type);
                    this.ReadRange(keywords, json, path);
                    break;
            }

            return new SchemaNode(type, json, [], []);
        }

        private SchemaNode ReadObject(Dictionary<string, LuaValue> keywords, JsonObject json, string path, int depth)
        {
            var propertiesPath = $"{path}.{PROPERTIES}";
            var declaredNames = new HashSet<string>(StringComparer.Ordinal);
            var readProperties = new SortedDictionary<string, JsonObject>(StringComparer.Ordinal);
            if (keywords.TryGetValue(PROPERTIES, out var propertiesValue))
            {
                if (ToolPluginLuaValues.TryReadTable(propertiesValue, out var propertiesTable))
                {
                    foreach (var (key, value) in ToolPluginLuaValues.Entries(propertiesTable))
                    {
                        if (!ToolPluginLuaValues.TryReadText(key, out var name) || !IsValidPropertyName(name))
                        {
                            this.issues.Add(ToolPluginIssues.InvalidPropertyName(propertiesPath, ToolPluginLuaValues.Describe(key)));
                            continue;
                        }

                        declaredNames.Add(name);
                        var propertyPath = $"{propertiesPath}.{name}";
                        if (!ToolPluginLuaValues.TryReadTable(value, out var propertyTable))
                        {
                            this.issues.Add(ToolPluginIssues.RequiredTable(propertyPath));
                            continue;
                        }

                        if (this.ReadNode(propertyTable, propertyPath, depth + 1) is { } property)
                            readProperties[name] = property.Json;
                    }
                }
                else
                    this.issues.Add(ToolPluginIssues.OptionalTable(propertiesPath));
            }

            var requiredPath = $"{path}.{REQUIRED}";
            var requiredNames = new List<string>();
            if (keywords.TryGetValue(REQUIRED, out var requiredValue))
            {
                if (ToolPluginLuaValues.TryReadTextList(requiredValue, out var names))
                {
                    foreach (var name in names)
                    {
                        if (!declaredNames.Contains(name))
                            this.issues.Add(ToolPluginIssues.UnknownRequiredProperty(requiredPath, name));
                        else if (requiredNames.Contains(name, StringComparer.Ordinal))
                            this.issues.Add(ToolPluginIssues.DuplicateEntry(requiredPath, name));
                        else
                            requiredNames.Add(name);
                    }
                }
                else
                    this.issues.Add(ToolPluginIssues.OptionalList(requiredPath));
            }

            // The conversion into strict mode makes only the arguments of the top level optional:
            if (depth > 0 && requiredNames.Count != declaredNames.Count)
                this.IsStrict = false;

            var properties = new JsonObject();
            foreach (var (name, property) in readProperties)
                properties[name] = property;

            json[PROPERTIES] = properties;
            json[REQUIRED] = new JsonArray(requiredNames.Select(JsonNode? (name) => JsonValue.Create(name)).ToArray());
            json[ADDITIONAL_PROPERTIES] = false;
            return new SchemaNode(TYPE_OBJECT, json, [..readProperties.Keys], requiredNames);
        }

        private void ReadItems(Dictionary<string, LuaValue> keywords, JsonObject json, string path, int depth)
        {
            var itemsPath = $"{path}.{ITEMS}";
            if (!keywords.TryGetValue(ITEMS, out var itemsValue) || !ToolPluginLuaValues.TryReadTable(itemsValue, out var itemsTable))
            {
                this.issues.Add(ToolPluginIssues.RequiredTable(itemsPath));
                return;
            }

            if (this.ReadNode(itemsTable, itemsPath, depth + 1) is { } items)
                json[ITEMS] = items.Json;
        }

        private void ReadEnum(Dictionary<string, LuaValue> keywords, JsonObject json, string path, string type)
        {
            if (!keywords.TryGetValue(ENUM, out var enumValue))
                return;

            var enumPath = $"{path}.{ENUM}";
            if (!ToolPluginLuaValues.TryReadTable(enumValue, out var enumTable) || !ToolPluginLuaValues.TryReadList(enumTable, out var values))
            {
                this.issues.Add(ToolPluginIssues.NoListOfValues(enumPath));
                return;
            }

            if (values.Count is 0)
            {
                this.issues.Add(ToolPluginIssues.EmptyEnum(enumPath));
                return;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var allowedValues = new JsonArray();
            foreach (var value in values)
            {
                var shown = ToolPluginLuaValues.Describe(value);
                JsonNode? allowedValue = type switch
                {
                    TYPE_STRING when ToolPluginLuaValues.TryReadText(value, out var text) => JsonValue.Create(text),
                    TYPE_NUMBER when ToolPluginLuaValues.TryReadNumber(value, out var number) => JsonValue.Create(number),
                    TYPE_INTEGER when ToolPluginLuaValues.TryReadNumber(value, out var number) && IsWholeNumber(number) => JsonValue.Create((long)number),

                    _ => null,
                };

                if (allowedValue is null)
                    this.issues.Add(ToolPluginIssues.EnumValueOfAnotherType(enumPath, shown, type));
                else if (!seen.Add(shown))
                    this.issues.Add(ToolPluginIssues.DuplicateEntry(enumPath, shown));
                else
                    allowedValues.Add(allowedValue);
            }

            json[ENUM] = allowedValues;
        }

        private void ReadLengths(Dictionary<string, LuaValue> keywords, JsonObject json, string path)
        {
            var minLength = this.ReadLength(keywords, json, path, MIN_LENGTH);
            var maxLength = this.ReadLength(keywords, json, path, MAX_LENGTH);
            if (minLength > maxLength)
                this.issues.Add(ToolPluginIssues.GreaterThan($"{path}.{MIN_LENGTH}", $"{path}.{MAX_LENGTH}"));
        }

        private int? ReadLength(Dictionary<string, LuaValue> keywords, JsonObject json, string path, string keyword)
        {
            if (!keywords.TryGetValue(keyword, out var value))
                return null;

            this.IsStrict = false;
            if (!ToolPluginLuaValues.TryReadNumber(value, out var number) || number < 0 || number > int.MaxValue || !IsWholeNumber(number))
            {
                this.issues.Add(ToolPluginIssues.NoWholeNumber($"{path}.{keyword}", ToolPluginLuaValues.Describe(value)));
                return null;
            }

            json[keyword] = (int)number;
            return (int)number;
        }

        private void ReadRange(Dictionary<string, LuaValue> keywords, JsonObject json, string path)
        {
            var minimum = this.ReadLimit(keywords, json, path, MINIMUM);
            var maximum = this.ReadLimit(keywords, json, path, MAXIMUM);
            if (minimum > maximum)
                this.issues.Add(ToolPluginIssues.GreaterThan($"{path}.{MINIMUM}", $"{path}.{MAXIMUM}"));
        }

        private double? ReadLimit(Dictionary<string, LuaValue> keywords, JsonObject json, string path, string keyword)
        {
            if (!keywords.TryGetValue(keyword, out var value))
                return null;

            this.IsStrict = false;
            if (!ToolPluginLuaValues.TryReadNumber(value, out var number))
            {
                this.issues.Add(ToolPluginIssues.NoNumber($"{path}.{keyword}"));
                return null;
            }

            json[keyword] = number;
            return number;
        }

        /// <summary>
        /// Whether a number is whole, and small enough that JSON readers of every kind take it exactly.
        /// </summary>
        private static bool IsWholeNumber(double number) => Math.Floor(number) == number && Math.Abs(number) <= MAX_SAFE_INTEGER;
    }
}