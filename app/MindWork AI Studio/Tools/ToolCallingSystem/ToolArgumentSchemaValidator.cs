using System.Globalization;
using System.Text.Json;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Checks the arguments a model passes against the JSON schema of a tool which comes from elsewhere,
/// such as a tool plugin.
/// </summary>
/// <remarks>
/// The tools of the app read their arguments with ToolArgumentReader. A tool which comes with a
/// schema only, and whose code AI Studio does not know, gets its arguments checked here, before any
/// of its code runs. A provider which binds the model to the schema does not catch everything, and
/// most tools of plugins are not strict anyway.<br/><br/>
/// The validator supports a subset of JSON schema, the one a tool plugin may use, and a caller with
/// a schema from elsewhere, such as an MCP server, has to keep to it as well:
/// <list type="bullet">
/// <item>Every value names its type, one of object, array, string, number, integer, and boolean, as a
/// single text. A schema without a type, with a list of types, or with another type refuses every
/// call, since its values cannot be checked.</item>
/// <item>The keywords it checks are properties, required, items, enum, minimum, maximum, minLength,
/// and maxLength. Every other keyword, such as pattern, format, or additionalProperties, is ignored,
/// and every object refuses properties it does not list.</item>
/// </list>
/// Refusals use the words of ToolArgumentReader: they name the argument, what arrived, what would
/// have been right, and that an optional argument may be left out. A null counts the same as leaving
/// an argument out. Every refusal, also one for a schema outside the subset, is an ArgumentException,
/// which the model reads as the result of the call.
/// </remarks>
internal static class ToolArgumentSchemaValidator
{
    private const string WHEN_LEFT_OUT = "if you do not need it";

    /// <summary>
    /// Checks the arguments of a call.
    /// </summary>
    /// <remarks>
    /// Throws an ArgumentException with the refusal for the model when an argument does not fit the
    /// schema.
    /// </remarks>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="schema">The JSON schema of the arguments, an object.</param>
    public static void Validate(JsonElement arguments, JsonElement schema)
    {
        if (arguments.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            CheckObject(EmptyObject(), schema, path: null);
            return;
        }

        if (arguments.ValueKind is not JsonValueKind.Object)
            throw new ArgumentException($"The arguments must be a JSON object, but were {ToolArgumentReader.Echo(arguments)}.");

        CheckObject(arguments, schema, path: null);
    }

    private static JsonElement EmptyObject()
    {
        using var document = JsonDocument.Parse("{}");
        return document.RootElement.Clone();
    }

    /// <summary>
    /// Checks the properties of an object, the arguments themselves included.
    /// </summary>
    /// <param name="value">The object.</param>
    /// <param name="schema">The schema of the object.</param>
    /// <param name="path">The name of the object, such as filter or filters[2], or null for the arguments themselves.</param>
    private static void CheckObject(JsonElement value, JsonElement schema, string? path)
    {
        var properties = schema.TryGetProperty("properties", out var declared) && declared.ValueKind is JsonValueKind.Object ? declared : EmptyObject();
        var required = new HashSet<string>(StringComparer.Ordinal);
        if (schema.TryGetProperty("required", out var requiredNames) && requiredNames.ValueKind is JsonValueKind.Array)
        {
            foreach (var name in requiredNames.EnumerateArray())
            {
                if (name.ValueKind is not JsonValueKind.String)
                    throw UnsupportedSchema(path, $"lists {ToolArgumentReader.Echo(name)} as a required property, which is not a name");

                required.Add(name.GetString()!);
            }
        }

        foreach (var property in value.EnumerateObject())
        {
            if (property.Value.ValueKind is JsonValueKind.Null || properties.TryGetProperty(property.Name, out _))
                continue;

            var names = properties.EnumerateObject().Select(declaredProperty => declaredProperty.Name).ToList();
            var known = names.Count is 0 ? "none" : string.Join(", ", names);
            throw path is null
                ? new ArgumentException($"The tool takes no argument '{property.Name}'. Its arguments are: {known}.")
                : new ArgumentException($"Argument '{path}' has no property '{property.Name}'. Its properties are: {known}.");
        }

        foreach (var declaredProperty in properties.EnumerateObject())
        {
            var name = path is null ? declaredProperty.Name : $"{path}.{declaredProperty.Name}";
            var isRequired = required.Contains(declaredProperty.Name);
            if (!value.TryGetProperty(declaredProperty.Name, out var propertyValue) || propertyValue.ValueKind is JsonValueKind.Null)
            {
                if (isRequired)
                    throw new ArgumentException($"Missing required argument '{name}'.");

                continue;
            }

            CheckValue(propertyValue, declaredProperty.Value, name, isRequired ? null : WHEN_LEFT_OUT);
        }
    }

    /// <summary>
    /// Checks one value against its schema.
    /// </summary>
    /// <param name="value">The value, never null.</param>
    /// <param name="schema">The schema of the value.</param>
    /// <param name="path">The name of the value, such as name, filter.name, or names[2].</param>
    /// <param name="whenLeftOut">What happens without the value, completing "Leave it out ...", or null for a required one.</param>
    private static void CheckValue(JsonElement value, JsonElement schema, string path, string? whenLeftOut)
    {
        if (!schema.TryGetProperty("type", out var declaredType))
            throw UnsupportedSchema(path, "names no type");

        if (declaredType.ValueKind is not JsonValueKind.String)
            throw UnsupportedSchema(path, $"names the type {ToolArgumentReader.Echo(declaredType)}, which is not a single text");

        var type = declaredType.GetString();
        switch (type)
        {
            case "string":
                CheckString(value, schema, path, whenLeftOut);
                break;

            case "number":
            case "integer":
                CheckNumber(value, schema, path, type is "integer", whenLeftOut);
                break;

            case "boolean":
                if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    throw InvalidArgument(path, value, "true or false", whenLeftOut);

                break;

            case "array":
                if (value.ValueKind is not JsonValueKind.Array)
                    throw InvalidArgument(path, value, "a list", whenLeftOut);

                if (schema.TryGetProperty("items", out var itemSchema))
                {
                    var position = 0;
                    foreach (var item in value.EnumerateArray())
                    {
                        if (item.ValueKind is JsonValueKind.Null)
                            throw InvalidArgument($"{path}[{position}]", item, "a value, not null", whenLeftOut);

                        CheckValue(item, itemSchema, $"{path}[{position}]", whenLeftOut);
                        position++;
                    }
                }

                break;

            case "object":
                if (value.ValueKind is not JsonValueKind.Object)
                    throw InvalidArgument(path, value, "an object", whenLeftOut);

                CheckObject(value, schema, path);
                break;

            default:
                throw UnsupportedSchema(path, $"names the type '{type}', which is none of object, array, string, number, integer, and boolean");
        }
    }

    private static void CheckString(JsonElement value, JsonElement schema, string path, string? whenLeftOut)
    {
        if (value.ValueKind is not JsonValueKind.String)
            throw InvalidArgument(path, value, "a string", whenLeftOut);

        CheckEnum(value, schema, path, whenLeftOut);

        // JSON schema counts characters as Unicode code points, so an emoji counts once:
        var length = value.GetString()!.EnumerateRunes().Count();
        if (schema.TryGetProperty("minLength", out var minLength) && length < minLength.GetDouble())
            throw ToolArgumentReader.Refusal($"Argument '{path}' must be at least {Number(minLength)} characters long, but was {ToolArgumentReader.Echo(value)}, which has {length}.", whenLeftOut);

        if (schema.TryGetProperty("maxLength", out var maxLength) && length > maxLength.GetDouble())
            throw ToolArgumentReader.Refusal($"Argument '{path}' must be at most {Number(maxLength)} characters long, but was {ToolArgumentReader.Echo(value)}, which has {length}.", whenLeftOut);
    }

    private static void CheckNumber(JsonElement value, JsonElement schema, string path, bool wholeNumber, string? whenLeftOut)
    {
        var hasMinimum = schema.TryGetProperty("minimum", out var minimum);
        var hasMaximum = schema.TryGetProperty("maximum", out var maximum);
        var noun = wholeNumber ? "an integer" : "a number";
        var expectation = (hasMinimum, hasMaximum) switch
        {
            (true, true) => $"{noun} from {Number(minimum)} to {Number(maximum)}",
            (true, false) => $"{noun} of at least {Number(minimum)}",
            (false, true) => $"{noun} of at most {Number(maximum)}",
            _ => noun,
        };

        if (value.ValueKind is not JsonValueKind.Number || !value.TryGetDouble(out var number) || !double.IsFinite(number))
            throw InvalidArgument(path, value, expectation, whenLeftOut);

        if (wholeNumber && Math.Floor(number) != number)
            throw InvalidArgument(path, value, expectation, whenLeftOut);

        if ((hasMinimum && number < minimum.GetDouble()) || (hasMaximum && number > maximum.GetDouble()))
            throw InvalidArgument(path, value, expectation, whenLeftOut);

        CheckEnum(value, schema, path, whenLeftOut);
    }

    private static void CheckEnum(JsonElement value, JsonElement schema, string path, string? whenLeftOut)
    {
        if (!schema.TryGetProperty("enum", out var allowedValues) || allowedValues.ValueKind is not JsonValueKind.Array)
            return;

        if (allowedValues.EnumerateArray().Any(allowedValue => JsonElement.DeepEquals(allowedValue, value)))
            return;

        // Written as JSON, so that "1" and 1, or a value with a comma, stay apart:
        var offered = string.Join(", ", allowedValues.EnumerateArray().Select(ToolArgumentReader.Echo));
        throw InvalidArgument(path, value, $"one of {offered}", whenLeftOut);
    }

    private static string Number(JsonElement value) => value.GetDouble().ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Refuses a call whose schema leaves the supported subset, since none of its values can be checked.
    /// </summary>
    /// <param name="path">The name of the value whose schema it is, or null for the arguments themselves.</param>
    /// <param name="problem">What the schema does, completing "The schema of argument 'x' ...".</param>
    private static ArgumentException UnsupportedSchema(string? path, string problem) => new(path is null
        ? $"The schema of the arguments {problem}, so AI Studio cannot check them. The tool cannot be used."
        : $"The schema of argument '{path}' {problem}, so AI Studio cannot check it. The tool cannot be used.");

    private static ArgumentException InvalidArgument(string path, JsonElement value, string expectation, string? whenLeftOut) =>
        ToolArgumentReader.Refusal($"Argument '{path}' must be {expectation}, but was {ToolArgumentReader.Echo(value)}.", whenLeftOut);
}