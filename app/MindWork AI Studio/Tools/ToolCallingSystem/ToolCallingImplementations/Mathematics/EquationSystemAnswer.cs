using System.Globalization;
using System.Text.Json.Nodes;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.EquationSystems;

using AngouriMath;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// Writes the solutions of a system of equations for the model.
/// </summary>
/// <param name="system">The system as read.</param>
/// <param name="solutions">What the tool found out about its solutions.</param>
/// <param name="issues">The issues of the result.</param>
internal sealed class EquationSystemAnswer(EquationSystem system, SystemSolutions solutions, List<string> issues)
{
    /// <summary>
    /// Adds the system and its solutions to the answer.
    /// </summary>
    /// <param name="json">The answer.</param>
    /// <exception cref="MathComputationException">The solutions are too long to return them.</exception>
    public void AddTo(JsonObject json)
    {
        var statement = system.Statement;
        AddUnlessTooLong(json, "expression", statement.Stringize());
        AddUnlessTooLong(json, "latex", statement.Latexize());
        json["variables"] = ArrayOf(system.Unknowns.Select(unknown => unknown.Name));
        CheckLength(solutions.Solutions);
        if (solutions.Solutions.Count > 0 || solutions.IsComplete)
            json["solutions"] = new JsonArray([..solutions.Solutions.Select(this.Write)]);

        if (solutions.FreeParameters.Count > 0)
            json["free_parameters"] = ArrayOf(solutions.FreeParameters);

        if (solutions.Condition is not null)
            json["condition"] = MathFormatting.ToText(solutions.Condition, "The condition of the solutions");

        json["complete"] = solutions.IsComplete;
        json["verification"] = solutions.Verification.ResultName;

        if (system.GivenVariables is { Count: > 0 } given)
            issues.Add($"These variables count as given, since argument '{ComputeSymbolicallyTool.VARIABLES_ARGUMENT}' does not name them: {string.Join(", ", given.Select(variable => variable.Name))}.");

        if (!solutions.IsComplete)
            issues.Add(solutions.Solutions.Count == 0
                ? "The tool found neither a solution of this system nor a proof that it has none."
                : "The tool cannot tell whether the system has further solutions.");
        else if (solutions.Solutions.Count == 0)
            issues.Add("The system has no solution.");
    }

    private JsonNode Write(SystemSolution solution)
    {
        var json = new JsonObject { ["values"] = this.WriteValues(solution.Values) };
        if (solution.Indices.Count == 0)
            return json;

        json["holds_for"] = SolutionWriter.DescribeIndices(solution.Indices);
        if (solution.Indices.All(index => index.Takes(0)))
            json["at_index_0"] = this.WriteValues([..solution.Values.Select(value => SolutionWriter.AtIndexZero(value, solution.Indices))]);

        return json;
    }

    private JsonObject WriteValues(IReadOnlyList<Entity> values) => new(system.Unknowns.Zip(values, (unknown, value) => KeyValuePair.Create<string, JsonNode?>(unknown.Name, SolutionWriter.Write(value))));

    private static void CheckLength(IReadOnlyList<SystemSolution> solutions)
    {
        var length = solutions.Sum(solution => solution.Values.Sum(value => (long)value.Stringize().Length));
        if (length > MathLimits.MAX_RESULT_LENGTH)
            throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"The solutions have {length:N0} characters together, but at most {MathLimits.MAX_RESULT_LENGTH:N0} are returned."));
    }

    private static void AddUnlessTooLong(JsonObject json, string name, string text)
    {
        // The tool writes some equations longer than the model did, which is no reason to refuse them:
        if (text.Length <= MathLimits.MAX_RESULT_LENGTH)
            json[name] = text;
    }

    private static JsonArray ArrayOf(IEnumerable<string> texts) => new([..texts.Select(text => JsonValue.Create(text))]);
}