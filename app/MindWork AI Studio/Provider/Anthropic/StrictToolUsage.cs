using System.Text.Json;

using AIStudio.Models;

namespace AIStudio.Provider.Anthropic;

/// <summary>
/// What strict tools use up of the limits Anthropic sets for one request.
/// </summary>
/// <param name="Tools">How many tools are strict.</param>
/// <param name="OptionalParameters">How many of their parameters may be left out, nested ones included.</param>
/// <param name="UnionParameters">How many of their parameters may take values of several types, nested ones included.</param>
public readonly record struct StrictToolUsage(int Tools, int OptionalParameters, int UnionParameters)
{
    /// <summary>
    /// What a request without any strict tool uses.
    /// </summary>
    public static readonly StrictToolUsage NONE = new(0, 0, 0);

    /// <summary>
    /// What one strict tool uses.
    /// </summary>
    /// <param name="inputSchema">The schema of its parameters.</param>
    public static StrictToolUsage Of(JsonElement inputSchema) => CountParameters(inputSchema) with { Tools = 1 };

    /// <summary>
    /// What both use together.
    /// </summary>
    public static StrictToolUsage operator +(StrictToolUsage left, StrictToolUsage right) => new(left.Tools + right.Tools, left.OptionalParameters + right.OptionalParameters, left.UnionParameters + right.UnionParameters);

    /// <summary>
    /// Whether this much is allowed. A limit nobody stated allows everything.
    /// </summary>
    /// <param name="limits">What the model allows.</param>
    public bool FitsInto(StrictToolLimits limits) =>
        IsWithin(this.Tools, limits.MaxTools) &&
        IsWithin(this.OptionalParameters, limits.MaxOptionalParameters) &&
        IsWithin(this.UnionParameters, limits.MaxUnionParameters);

    private static bool IsWithin(int used, int? limit) => limit is null || used <= limit;

    /// <summary>
    /// Counts the parameters of a schema, and those of every schema inside it.
    /// </summary>
    /// <remarks>
    /// Follows the keywords which hold further schemas and which strict mode supports. The schemas
    /// of the app nest through lists of objects alone, while a tool from elsewhere may use the others.
    /// </remarks>
    private static StrictToolUsage CountParameters(JsonElement schema)
    {
        var usage = NONE;
        if (schema.ValueKind is not JsonValueKind.Object)
            return usage;

        var requiredNames = ReadRequiredNames(schema);
        foreach (var keyword in schema.EnumerateObject())
        {
            switch (keyword.Name)
            {
                case "properties" when keyword.Value.ValueKind is JsonValueKind.Object:
                    foreach (var parameter in keyword.Value.EnumerateObject())
                    {
                        var isOptional = !requiredNames.Contains(parameter.Name);
                        usage += new StrictToolUsage(0, isOptional ? 1 : 0, HasUnionType(parameter.Value) ? 1 : 0);
                        usage += CountParameters(parameter.Value);
                    }

                    break;

                case "$defs" when keyword.Value.ValueKind is JsonValueKind.Object:
                    foreach (var definition in keyword.Value.EnumerateObject())
                        usage += CountParameters(definition.Value);

                    break;

                case "anyOf" or "allOf" when keyword.Value.ValueKind is JsonValueKind.Array:
                    foreach (var part in keyword.Value.EnumerateArray())
                        usage += CountParameters(part);

                    break;

                case "items":
                    usage += CountParameters(keyword.Value);
                    break;
            }
        }

        return usage;
    }

    private static HashSet<string> ReadRequiredNames(JsonElement schema)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (!schema.TryGetProperty("required", out var required) || required.ValueKind is not JsonValueKind.Array)
            return names;

        foreach (var name in required.EnumerateArray())
            if (name.ValueKind is JsonValueKind.String)
                names.Add(name.GetString()!);

        return names;
    }

    private static bool HasUnionType(JsonElement parameter)
    {
        if (parameter.ValueKind is not JsonValueKind.Object)
            return false;

        if (parameter.TryGetProperty("anyOf", out _))
            return true;

        return parameter.TryGetProperty("type", out var type) && type.ValueKind is JsonValueKind.Array;
    }
}