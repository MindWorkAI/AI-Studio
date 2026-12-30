using System.Text.Json.Nodes;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.EquationSystems;

using AngouriMath;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// Writes the solutions of equations for the model.
/// </summary>
internal static class SolutionWriter
{
    private const int DIGITS = 15;

    /// <summary>
    /// Writes a member of the solutions, and for a member of a family the values its indices take and its solution for the index 0.
    /// </summary>
    /// <param name="member">The solution.</param>
    /// <returns>The solution as JSON.</returns>
    public static JsonObject Write(SolutionMember member)
    {
        var json = Write(member.Value);
        if (member.Indices.Count == 0)
            return json;

        json["holds_for"] = DescribeIndices(member.Indices);
        if (!HasMemberAtIndexZero(member))
            return json;

        json["at_index_0"] = Write(AtIndexZero(WithoutCondition(member.Value), member.Indices));
        return json;
    }

    /// <summary>
    /// Writes a single value, with its condition apart when it has one, and with its decimal.
    /// </summary>
    /// <param name="solution">The value.</param>
    /// <returns>The value as JSON.</returns>
    public static JsonObject Write(Entity solution)
    {
        var condition = (solution as Entity.Providedf)?.Predicate;
        solution = WithoutCondition(solution);
        var json = new JsonObject
        {
            ["value"] = MathFormatting.ToText(solution, "A solution"),
            ["latex"] = MathFormatting.ToLatex(solution, "The LaTeX of a solution"),
        };

        if (condition is not null)
            json["condition"] = MathFormatting.ToText(condition, "The condition of a solution");

        if (MathVariables.HasAny(solution))
            return json;

        try
        {
            var value = NumericEvaluator.Evaluate(solution, DIGITS, CancellationToken.None);
            json["decimal"] = MathFormatting.FormatNumber(value.Value, Math.Max(value.Digits, 1));
            json["real"] = value.Value.ImaginaryPart.EDecimal.IsZero;
        }
        catch (MathComputationException)
        {
            // A solution without a value, such as NaN, keeps only its exact form.
        }

        return json;
    }

    /// <summary>
    /// Writes a polynomial whose roots are all solutions.
    /// </summary>
    /// <param name="polynomial">The polynomial.</param>
    /// <returns>The polynomial as JSON.</returns>
    public static JsonObject WriteRootOf(Entity polynomial) => new()
    {
        ["root_of"] = MathFormatting.ToText(polynomial, "A polynomial of the solutions"),
        ["root_of_latex"] = MathFormatting.ToLatex(polynomial, "The LaTeX of a polynomial of the solutions"),
    };

    /// <summary>
    /// Writes all roots of a polynomial which are the solutions of a single equation, with their decimals.
    /// </summary>
    /// <param name="roots">The roots, which have numbers.</param>
    /// <param name="condition">Where the roots are solutions, or null when they always are.</param>
    /// <returns>The roots as JSON.</returns>
    public static JsonObject WriteRoots(SystemRoots roots, Entity? condition)
    {
        var json = WriteRootOf(roots.Polynomial);
        json["decimals"] = new JsonArray([..roots.Numbers.Select(values => JsonValue.Create(MathFormatting.FormatNumber(values[0], DIGITS)))]);
        if (condition is not null)
            json["condition"] = MathFormatting.ToText(condition, "The condition of a solution");

        return json;
    }

    /// <summary>
    /// Says which values the indices of a family take.
    /// </summary>
    /// <param name="indices">The indices.</param>
    /// <returns>The text, e.g., every integer n.</returns>
    public static string DescribeIndices(IReadOnlyList<SolutionIndex> indices) => string.Join(" and ", indices.Select(DescribeIndex));

    /// <summary>
    /// The member of a family for the index 0.
    /// </summary>
    /// <remarks>
    /// To simplify the roots of a polynomial of degree 4 takes AngouriMath half a second each, and they come out as long as before.
    /// So a long value only loses the terms with the index.
    /// </remarks>
    /// <param name="value">The value of the family.</param>
    /// <param name="indices">The indices, each of which takes 0.</param>
    /// <returns>The value for the index 0.</returns>
    public static Entity AtIndexZero(Entity value, IReadOnlyList<SolutionIndex> indices)
    {
        var member = indices.Aggregate(value, (solution, index) => solution.Substitute(index.Variable, 0));
        return ExpressionSize.Of(member) > MathLimits.MAX_RESULT_SIMPLIFICATION_SIZE ? member.InnerSimplified : member.Simplify();
    }

    /// <summary>
    /// Whether the index 0 belongs to a family, which it does not for 1 / (2 * pi * n) provided not n = 0.
    /// </summary>
    private static bool HasMemberAtIndexZero(SolutionMember member) => member.Indices.All(index => index.Takes(0))
        && (member.Value is not Entity.Providedf(_, var condition) || !NumericCheck.IsViolated(condition, member.Indices.ToDictionary(index => index.Variable, _ => (Entity)0)));

    private static Entity WithoutCondition(Entity solution) => solution is Entity.Providedf(var value, _) ? value : solution;

    private static string DescribeIndex(SolutionIndex index) => index.Over is Entity.Set.SpecialSet.Integers
        ? $"every integer {index.Variable.Name}"
        : $"every {index.Variable.Name} in {MathFormatting.ToText(index.Over, "The set of an index")}";
}