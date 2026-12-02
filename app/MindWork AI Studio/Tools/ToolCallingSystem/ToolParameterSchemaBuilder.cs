using System.Text.Json;
using System.Text.Json.Nodes;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Builds the JSON Schema describing a tool's arguments.
/// </summary>
/// <remarks>
/// The schema is written the ordinary JSON Schema way: an optional argument is simply absent
/// from the required list. Providers whose APIs want it differently get it converted in their
/// adapter — OpenAI's strict mode, for instance, wants every argument required and the optional
/// ones nullable instead.<br/><br/>
/// Argument names come in as constants that the reading code shares, so the schema and the code
/// pulling the values apart cannot drift.
/// </remarks>
public sealed class ToolParameterSchemaBuilder
{
    private readonly JsonObject properties = new();
    private readonly List<string> requiredNames = [];

    public static ToolParameterSchemaBuilder Create() => new();

    public ToolParameterSchemaBuilder RequiredString(string name, string description) => this.Add(name, "string", description, isRequired: true);

    public ToolParameterSchemaBuilder OptionalString(string name, string description) => this.Add(name, "string", description, isRequired: false);

    public ToolParameterSchemaBuilder RequiredInteger(string name, string description) => this.Add(name, "integer", description, isRequired: true);

    public ToolParameterSchemaBuilder OptionalInteger(string name, string description) => this.Add(name, "integer", description, isRequired: false);

    public ToolParameterSchemaBuilder OptionalBoolean(string name, string description) => this.Add(name, "boolean", description, isRequired: false);

    public ToolParameterSchemaBuilder RequiredEnum(string name, string description, params string[] allowedValues) => this.Add(name, "string", description, isRequired: true, allowedValues);

    public ToolParameterSchemaBuilder OptionalEnum(string name, string description, params string[] allowedValues) => this.Add(name, "string", description, isRequired: false, allowedValues);

    /// <summary>
    /// An argument the model may leave out or pass as a list of strings.
    /// </summary>
    /// <remarks>
    /// With allowed values, every entry of the list has to be one of them, such as the data sources
    /// Semantic Search may be asked to search. How many entries the list holds is for the tool to
    /// check, like everything else a model passes.
    /// </remarks>
    public ToolParameterSchemaBuilder OptionalStringArray(string name, string description, params string[] allowedValues)
    {
        var items = new JsonObject
        {
            ["type"] = "string",
        };

        if (allowedValues is { Length: > 0 })
            items["enum"] = new JsonArray([..allowedValues.Select(value => JsonValue.Create(value))]);

        this.properties[name] = new JsonObject
        {
            ["type"] = "array",
            ["description"] = description,
            ["items"] = items,
        };

        return this;
    }

    /// <summary>
    /// An argument the model always passes as a list of strings.
    /// </summary>
    /// <remarks>
    /// How many entries the list holds is for the tool to check, like everything else a model passes.
    /// </remarks>
    public ToolParameterSchemaBuilder RequiredStringArray(string name, string description) => this.AddArray(name, description, new JsonObject { ["type"] = "string" });

    /// <summary>
    /// An argument the model always passes as a list of numbers.
    /// </summary>
    public ToolParameterSchemaBuilder RequiredNumberArray(string name, string description) => this.AddArray(name, description, new JsonObject { ["type"] = "number" });

    /// <summary>
    /// An argument the model always passes as a list of objects, each described by its own builder.
    /// </summary>
    /// <remarks>
    /// Every property of such an object has to be required. Strict mode, as OpenAI enforces it, wants
    /// every property of a nested object required, and OpenAIStrictToolSchema converts only the
    /// arguments themselves. An object with an optional property would therefore be refused by OpenAI.
    /// </remarks>
    /// <param name="name">The argument.</param>
    /// <param name="description">What the list holds, for the model.</param>
    /// <param name="item">The properties of one object of the list, all of them required.</param>
    /// <exception cref="ArgumentException">The object has an optional property.</exception>
    public ToolParameterSchemaBuilder RequiredObjectArray(string name, string description, ToolParameterSchemaBuilder item)
    {
        var optionalNames = item.properties.Select(property => property.Key).Where(propertyName => !item.requiredNames.Contains(propertyName)).ToList();
        if (optionalNames.Count > 0)
            throw new ArgumentException($"Every property of an object in a list has to be required, but {string.Join(", ", optionalNames)} is optional.", nameof(item));

        return this.AddArray(name, description, item.BuildNode());
    }

    /// <summary>
    /// Produces the finished schema.
    /// </summary>
    /// <remarks>
    /// Additional properties are refused: an argument AI Studio does not know about is a
    /// misunderstanding, not something to pass on to a tool.
    /// </remarks>
    public JsonElement Build()
    {
        using var document = JsonDocument.Parse(this.BuildNode().ToJsonString());
        return document.RootElement.Clone();
    }

    private JsonObject BuildNode() => new()
    {
        ["type"] = "object",
        ["properties"] = this.properties.DeepClone(),
        ["required"] = new JsonArray([..this.requiredNames.Select(name => JsonValue.Create(name))]),
        ["additionalProperties"] = false,
    };

    private ToolParameterSchemaBuilder AddArray(string name, string description, JsonObject items)
    {
        this.properties[name] = new JsonObject
        {
            ["type"] = "array",
            ["description"] = description,
            ["items"] = items,
        };

        this.requiredNames.Add(name);
        return this;
    }

    private ToolParameterSchemaBuilder Add(string name, string jsonType, string description, bool isRequired, IReadOnlyList<string>? allowedValues = null)
    {
        var property = new JsonObject
        {
            ["type"] = jsonType,
            ["description"] = description,
        };

        if (allowedValues is { Count: > 0 })
            property["enum"] = new JsonArray([..allowedValues.Select(value => JsonValue.Create(value))]);

        this.properties[name] = property;
        if (isRequired)
            this.requiredNames.Add(name);

        return this;
    }
}