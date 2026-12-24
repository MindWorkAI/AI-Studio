namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// A name with its value, as a model passes several of them in a list, e.g., the placeholders of a document template.
/// </summary>
/// <remarks>
/// A list of such pairs rather than an object whose properties are the names: not every provider takes a schema for an
/// object whose properties nobody knows beforehand. EntrySchema describes a pair, and ToolArgumentReader reads it, so both
/// name the properties alike.
/// </remarks>
/// <param name="Name">The name, trimmed and never empty.</param>
/// <param name="Value">The value, exactly as the model passed it; it may be empty.</param>
internal sealed record NamedArgumentValue(string Name, string Value)
{
    /// <summary>
    /// The property of a pair which holds the name.
    /// </summary>
    public const string NAME_PROPERTY = "name";

    /// <summary>
    /// The property of a pair which holds the value.
    /// </summary>
    public const string VALUE_PROPERTY = "value";

    /// <summary>
    /// The property of a group which holds its pairs, see GroupSchema.
    /// </summary>
    public const string VALUES_PROPERTY = "values";

    /// <summary>
    /// The schema of a pair, for a list which ToolArgumentReader.ReadOptionalNamedValues reads.
    /// </summary>
    /// <param name="nameDescription">What the model is told about the name.</param>
    /// <param name="valueDescription">What the model is told about the value.</param>
    public static ToolParameterSchemaBuilder EntrySchema(string nameDescription, string valueDescription) => ToolParameterSchemaBuilder.Create()
        .RequiredString(NAME_PROPERTY, nameDescription)
        .RequiredString(VALUE_PROPERTY, valueDescription);

    /// <summary>
    /// The schema of a group of pairs, for a list which ToolArgumentReader.ReadOptionalNamedValueGroups reads.
    /// </summary>
    /// <param name="valuesDescription">What the model is told about the pairs of a group.</param>
    /// <param name="entrySchema">The schema of a pair, see EntrySchema.</param>
    public static ToolParameterSchemaBuilder GroupSchema(string valuesDescription, ToolParameterSchemaBuilder entrySchema) => ToolParameterSchemaBuilder.Create()
        .RequiredObjectArray(VALUES_PROPERTY, valuesDescription, entrySchema);
}