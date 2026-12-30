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
    /// About how many characters a value takes next to its text: its LaTeX, its decimal, and the names of all of them.
    /// </summary>
    private const int CHARACTERS_NEXT_TO_VALUE = 60;

    /// <summary>
    /// How many characters a decimal of a root takes next to its text and the name of its unknown, i.e., the quotation marks, the colon, and the comma.
    /// </summary>
    private const int CHARACTERS_NEXT_TO_DECIMAL = 6;

    private readonly Dictionary<Entity, JsonNode> writtenValues = [];

    private readonly Dictionary<Entity, Entity> valuesAtIndexZero = [];

    /// <summary>
    /// How many characters the decimals of the roots may still take.
    /// </summary>
    private long remainingLength;

    private bool leavesOutDecimals;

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
        this.remainingLength = MathLimits.MAX_RESULT_LENGTH - LengthOf(solutions.Solutions);
        if (solutions.Solutions.Count > 0 || solutions.IsComplete)
            json["solutions"] = new JsonArray([..solutions.Solutions.Select((solution, index) => this.Write(solution, index + 1))]);

        if (solutions.FreeParameters.Count > 0)
            json["free_parameters"] = ArrayOf(solutions.FreeParameters);

        if (solutions.Condition is not null)
            json["condition"] = MathFormatting.ToText(solutions.Condition, "The condition of the solutions");

        // A solution without any values says less than the model asked for:
        json["complete"] = solutions.IsComplete && !this.leavesOutDecimals && solutions.Solutions.All(solution => solution.Roots is not { Numbers.Count: 0 });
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

    private JsonNode Write(SystemSolution solution, int number)
    {
        var json = new JsonObject { ["values"] = this.WriteValues(solution.Values) };
        if (solution.Roots is { } roots)
        {
            json["values"]![roots.Unknown.Name] = new JsonObject
            {
                ["root_of"] = MathFormatting.ToText(roots.Polynomial, "A polynomial of the solutions"),
                ["root_of_latex"] = MathFormatting.ToLatex(roots.Polynomial, "The LaTeX of a polynomial of the solutions"),
            };

            if (roots.Numbers.Count > 0 && this.WriteDecimals(roots, number) is { } decimals)
                json["decimals"] = decimals;
        }

        if (solution.Condition is not null)
            json["condition"] = MathFormatting.ToText(solution.Condition, "The condition of a solution");

        if (solution.Indices.Count == 0)
            return json;

        json["holds_for"] = SolutionWriter.DescribeIndices(solution.Indices);
        if (solution.Indices.All(index => index.Takes(0)) && (solution.Condition is null || !NumericCheck.IsViolated(solution.Condition, solution.Indices.ToDictionary(index => index.Variable, _ => (Entity)0))))
            json["at_index_0"] = this.WriteValues([..solution.Values.Select(value => this.AtIndexZero(value, solution.Indices))]);

        return json;
    }

    /// <summary>
    /// The member of a family for the index 0, which several solutions may have in common, see Write.
    /// </summary>
    private Entity AtIndexZero(Entity value, IReadOnlyList<SolutionIndex> indices)
    {
        if (!this.valuesAtIndexZero.TryGetValue(value, out var member))
            this.valuesAtIndexZero[value] = member = SolutionWriter.AtIndexZero(value, indices);

        return member;
    }

    private JsonObject WriteValues(IReadOnlyList<Entity> values) => new(system.Unknowns.Zip(values, (unknown, value) => KeyValuePair.Create<string, JsonNode?>(unknown.Name, this.Write(value))));

    /// <summary>
    /// Writes a value, or takes it from another solution which has the same one.
    /// </summary>
    private JsonNode Write(Entity value)
    {
        if (!this.writtenValues.TryGetValue(value, out var json))
            this.writtenValues[value] = json = SolutionWriter.Write(value);

        return json.DeepClone();
    }

    /// <summary>
    /// Writes the decimals of a solution with the roots of a polynomial, unless they would make the answer too long. The exact solution then stands without them.
    /// </summary>
    private JsonArray? WriteDecimals(SystemRoots roots, int number)
    {
        string[][] texts = [..roots.Numbers.Select(values => values.Select(value => MathFormatting.FormatNumber(value, ResultDecimals.DIGITS)).ToArray())];
        var length = texts.Sum(values => values.Zip(system.Unknowns).Sum(pair => (long)pair.First.Length + pair.Second.Name.Length + CHARACTERS_NEXT_TO_DECIMAL));
        if (length > this.remainingLength)
        {
            this.leavesOutDecimals = true;
            issues.Add(string.Create(CultureInfo.InvariantCulture, $"Solution {number}: the decimals are left out, since the solutions would have more than {MathLimits.MAX_RESULT_LENGTH:N0} characters with them."));
            return null;
        }

        this.remainingLength -= length;
        return new([..texts.Select(values => new JsonObject(system.Unknowns.Zip(values, (unknown, text) => KeyValuePair.Create<string, JsonNode?>(unknown.Name, text))))]);
    }

    /// <summary>
    /// About how many characters the solutions have together, without the decimals of the roots.
    /// </summary>
    /// <exception cref="MathComputationException">They are too long to return them.</exception>
    private static long LengthOf(IReadOnlyList<SystemSolution> solutions)
    {
        var lengths = solutions.SelectMany(solution => solution.Values.Append(solution.Roots?.Polynomial)).OfType<Entity>().Distinct().ToDictionary(value => value, value => value.Stringize().Length + CHARACTERS_NEXT_TO_VALUE);
        var length = solutions.Sum(solution => solution.Values.Append(solution.Roots?.Polynomial).OfType<Entity>().Sum(value => (long)lengths[value]));
        if (length > MathLimits.MAX_RESULT_LENGTH)
            throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"The solutions have about {length:N0} characters together, but at most {MathLimits.MAX_RESULT_LENGTH:N0} are returned."));

        return length;
    }

    private static void AddUnlessTooLong(JsonObject json, string name, string text)
    {
        // The tool writes some equations longer than the model did, which is no reason to refuse them:
        if (text.Length <= MathLimits.MAX_RESULT_LENGTH)
            json[name] = text;
    }

    private static JsonArray ArrayOf(IEnumerable<string> texts) => new([..texts.Select(text => JsonValue.Create(text))]);
}