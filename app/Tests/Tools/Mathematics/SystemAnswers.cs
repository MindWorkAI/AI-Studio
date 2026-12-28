using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using AngouriMath;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Asks solve_system of compute_symbolically for the solutions of a system, and reads its answers.
/// </summary>
internal static class SystemAnswers
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    public static async Task<JsonObject> Solve(string equations, params string[] variables)
    {
        var json = new JsonObject { ["operation"] = "solve_system", ["expression"] = equations, ["variables"] = new JsonArray([..variables.Select(variable => JsonValue.Create(variable))]) };
        using var document = JsonDocument.Parse(json.ToString());
        var arguments = document.RootElement.Clone();
        return await SERVICE.ComputeAsync(token => ComputeSymbolicallyTool.Compute(ComputeSymbolicallyTool.ReadRequest(arguments), NullLogger.Instance, token));
    }

    public static string Text(JsonNode json, string property) => json[property]!.GetValue<string>();

    public static bool IsComplete(JsonObject json) => json["complete"]!.GetValue<bool>();

    public static IEnumerable<string> Issues(JsonObject json) => json["issues"]?.AsArray().Select(issue => issue!.GetValue<string>()) ?? [];

    /// <summary>
    /// The solutions in short, e.g., x = 3, y = 4, or x = root of x ^ 3 - 2, y = 2 * x, or x = 1 / p_1, y = p_1, not p_1 = 0.
    /// </summary>
    public static string[] Solutions(JsonObject json) =>
    [
        ..json["solutions"]!.AsArray().Select(solution => string.Join(", ", solution!["values"]!.AsObject().Select(value => value.Value!["root_of"] is { } polynomial
            ? $"{value.Key} = root of {polynomial.GetValue<string>()}"
            : $"{value.Key} = {Text(value.Value!, "value")}").Concat(new[] { solution["condition"], solution["holds_for"] }.OfType<JsonNode>().Select(text => text.GetValue<string>()))))
    ];

    /// <summary>
    /// Whether some numbers are among the solutions, with the free parameters taking the values they stand for.
    /// </summary>
    public static bool HasSolution(JsonObject json, IReadOnlyDictionary<string, Entity> numbers) => json["solutions"]!.AsArray().Any(solution => Holds(solution!, numbers));

    private static bool Holds(JsonNode solution, IReadOnlyDictionary<string, Entity> numbers)
    {
        // Each value, or the polynomial of its roots, is an expression in the unknown which stays, and in the parameters:
        var values = solution["values"]!.AsObject().ToDictionary(value => value.Key, value => value.Value!["value"]?.GetValue<string>());
        var known = values.Where(value => value.Value?.StartsWith("p_", StringComparison.Ordinal) is true && value.Value.Length == "p_1".Length).Select(value => KeyValuePair.Create(value.Value!, numbers[value.Key])).Concat(numbers).ToArray();
        return (solution["condition"] is not { } condition || IsFulfilled(condition.GetValue<string>())) && values.All(value => value.Value is { } text
            ? ValueOf(text) is { } number && IsZero(number - numbers[value.Key])
            : ValueOf(Text(solution["values"]![value.Key]!, "root_of")) is { } remainder && IsZero(remainder));

        Entity? ValueOf(string text)
        {
            var value = known.Aggregate(MathExpressionReader.Read(text, "value"), (expression, pair) => expression.Substitute(MathS.Var(pair.Key), pair.Value));
            return value.Evaled is Entity.Number.Complex { IsFinite: true } number ? number : null;
        }

        bool IsFulfilled(string text) => ValueOf(text["not ".Length..^" = 0".Length]) is { } number && !IsZero(number);
    }

    private static bool IsZero(Entity number) => (double)number.Abs().EvalNumerical() < 1e-20;
}