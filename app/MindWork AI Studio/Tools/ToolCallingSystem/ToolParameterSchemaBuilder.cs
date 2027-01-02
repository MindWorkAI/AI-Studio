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

    public ToolParameterSchemaBuilder RequiredNumber(string name, string description) => this.Add(name, "number", description, isRequired: true);

    public ToolParameterSchemaBuilder OptionalNumber(string name, string description) => this.Add(name, "number", description, isRequired: false);

    public ToolParameterSchemaBuilder RequiredBoolean(string name, string description) => this.Add(name, "boolean", description, isRequired: true);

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
    /// An argument the model always has to pass, as a list of strings, such as the phrases of a search.
    /// </summary>
    /// <remarks>
    /// How many entries the list holds is for the tool to check, like everything else a model passes.
    /// </remarks>
    public ToolParameterSchemaBuilder RequiredStringArray(string name, string description)
    {
        this.properties[name] = new JsonObject
        {
            ["type"] = "array",
            ["description"] = description,
            ["items"] = new JsonObject { ["type"] = "string" }
        };

        this.requiredNames.Add(name);
        return this;
    }

    /// <summary>
    /// An argument the model always has to pass, as a list of numbers, such as the values of a series.
    /// </summary>
    /// <remarks>
    /// How many entries the list holds is for the tool to check, like everything else a model passes.
    /// </remarks>
    public ToolParameterSchemaBuilder RequiredNumberArray(string name, string description)
    {
        this.requiredNames.Add(name);
        return this.AddArray(name, description, "number");
    }

    /// <summary>
    /// An argument the model always has to pass, as a list of whole numbers, such as the numbers of payments.
    /// </summary>
    /// <remarks>
    /// How many entries the list holds is for the tool to check, like everything else a model passes.
    /// </remarks>
    public ToolParameterSchemaBuilder RequiredIntegerArray(string name, string description)
    {
        this.requiredNames.Add(name);
        return this.OptionalIntegerArray(name, description);
    }

    /// <summary>
    /// An argument the model may leave out or pass as a list of whole numbers, such as how often each of several things happens.
    /// </summary>
    /// <remarks>
    /// How many entries the list holds is for the tool to check, like everything else a model passes.
    /// </remarks>
    public ToolParameterSchemaBuilder OptionalIntegerArray(string name, string description) => this.AddArray(name, description, "integer");

    /// <summary>
    /// An argument the model always has to pass, as a list of lists of strings, such as the rows of a table.
    /// </summary>
    /// <remarks>
    /// How many lists there are, and how many strings each of them holds, is for the tool to check, like everything else a
    /// model passes.
    /// </remarks>
    public ToolParameterSchemaBuilder RequiredStringLists(string name, string description)
    {
        this.requiredNames.Add(name);
        return this.OptionalStringLists(name, description);
    }

    /// <summary>
    /// An argument the model may leave out or pass as a list of lists of strings, such as the rows of a matrix.
    /// </summary>
    /// <remarks>
    /// How many lists there are, and how many strings each of them holds, is for the tool to check, like everything else a
    /// model passes.
    /// </remarks>
    public ToolParameterSchemaBuilder OptionalStringLists(string name, string description)
    {
        this.properties[name] = new JsonObject
        {
            ["type"] = "array",
            ["description"] = description,
            ["items"] = new JsonObject
            {
                ["type"] = "array",
                ["items"] = new JsonObject { ["type"] = "string" }
            }
        };

        return this;
    }

    /// <summary>
    /// An argument the model may leave out or pass as a list of objects, such as the placeholders of a document with their values.
    /// </summary>
    /// <remarks>
    /// How many entries the list holds, and whether they fit together, is for the tool to check, like everything else a
    /// model passes.
    /// </remarks>
    /// <param name="name">The argument.</param>
    /// <param name="description">What the model is told about it.</param>
    /// <param name="entry">The properties of every entry, all of them required, see AddObjectArray.</param>
    public ToolParameterSchemaBuilder OptionalObjectArray(string name, string description, ToolParameterSchemaBuilder entry) => this.AddObjectArray(name, description, isRequired: false, entry);

    /// <summary>
    /// An argument the model always has to pass, as a list of objects.
    /// </summary>
    /// <remarks>
    /// How many entries the list holds, and whether they fit together, is for the tool to check, like everything else a
    /// model passes.
    /// </remarks>
    /// <param name="name">The argument.</param>
    /// <param name="description">What the model is told about it.</param>
    /// <param name="entry">The properties of every entry, all of them required, see AddObjectArray.</param>
    public ToolParameterSchemaBuilder RequiredObjectArray(string name, string description, ToolParameterSchemaBuilder entry) => this.AddObjectArray(name, description, isRequired: true, entry);

    /// <summary>
    /// Produces the finished schema.
    /// </summary>
    /// <remarks>
    /// Additional properties are refused: an argument AI Studio does not know about is a
    /// misunderstanding, not something to pass on to a tool.
    /// </remarks>
    public JsonElement Build()
    {
        using var document = JsonDocument.Parse(this.ToObjectSchema().ToJsonString());
        return document.RootElement.Clone();
    }

    private JsonObject ToObjectSchema() => new()
    {
        ["type"] = "object",
        ["properties"] = this.properties.DeepClone(),
        ["required"] = new JsonArray([..this.requiredNames.Select(name => JsonValue.Create(name))]),
        ["additionalProperties"] = false,
    };

    /// <remarks>
    /// The strict mode of OpenAI refuses an optional property at any depth, while OpenAIStrictToolSchema translates only
    /// the arguments themselves. So an entry says that something is missing with an empty text, or its tool reads two lists.
    /// </remarks>
    private ToolParameterSchemaBuilder AddObjectArray(string name, string description, bool isRequired, ToolParameterSchemaBuilder entry)
    {
        if (entry.requiredNames.Count != entry.properties.Count)
            throw new ArgumentException("Every property of an entry has to be required.", nameof(entry));

        this.properties[name] = new JsonObject
        {
            ["type"] = "array",
            ["description"] = description,
            ["items"] = entry.ToObjectSchema(),
        };

        if (isRequired)
            this.requiredNames.Add(name);

        return this;
    }

    private ToolParameterSchemaBuilder AddArray(string name, string description, string itemType)
    {
        this.properties[name] = new JsonObject
        {
            ["type"] = "array",
            ["description"] = description,
            ["items"] = new JsonObject { ["type"] = itemType },
        };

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