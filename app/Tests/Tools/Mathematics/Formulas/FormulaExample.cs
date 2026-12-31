using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Formulas;

namespace AIStudio.Tests.Tools.Mathematics.Formulas;

/// <summary>
/// A worked example of a formula which somebody else computed, with the page it comes from.
/// </summary>
public sealed record FormulaExample
{
    public required Formula Formula { get; init; }

    /// <summary>
    /// The page with the example.
    /// </summary>
    public required string Origin { get; init; }

    /// <summary>
    /// The values of the variables, in the plain syntax of the Mathematics tools.
    /// </summary>
    public IReadOnlyDictionary<FormulaVariable, string> Values { get; init; } = new Dictionary<FormulaVariable, string>();

    /// <summary>
    /// The values of the variables which stand for a list.
    /// </summary>
    public IReadOnlyDictionary<FormulaVariable, IReadOnlyList<string>> Lists { get; init; } = new Dictionary<FormulaVariable, IReadOnlyList<string>>();

    /// <summary>
    /// The result which the page states.
    /// </summary>
    public required double Expected { get; init; }

    /// <summary>
    /// How far the formula may be off: half a unit of the last digit which the page shows, unless the page says or shows that it computed with rounded numbers.
    /// </summary>
    public required double Tolerance { get; init; }

    /// <summary>
    /// The values for a computation.
    /// </summary>
    public FormulaValues ReadValues()
    {
        var values = new FormulaValues();
        foreach (var (variable, text) in this.Values)
            values.Set(variable, MathExpressionReader.Read(text, variable.Symbol));

        foreach (var (variable, texts) in this.Lists)
            values.SetList(variable, [..texts.Select(text => MathExpressionReader.Read(text, variable.Symbol))]);

        return values;
    }

    // Names the test case:
    public override string ToString() => $"{this.Formula.Id} = {this.Expected}";
}