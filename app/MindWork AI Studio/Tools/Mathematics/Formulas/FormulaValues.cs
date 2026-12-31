using AngouriMath;

namespace AIStudio.Tools.Mathematics.Formulas;

/// <summary>
/// What the variables of a formula stand for in one computation: numbers, or other expressions in a proof.
/// </summary>
/// <remarks>
/// Create it inside a computation of MathComputationService, since it holds expressions.
/// </remarks>
public sealed class FormulaValues
{
    private readonly Dictionary<FormulaVariable, Entity> singleValues = [];

    private readonly Dictionary<FormulaVariable, IReadOnlyList<Entity>> lists = [];

    /// <summary>
    /// The variables which have a single value.
    /// </summary>
    public IReadOnlyDictionary<FormulaVariable, Entity> SingleValues => this.singleValues;

    /// <summary>
    /// The variables which stand for a list of values, in the order of their index.
    /// </summary>
    public IReadOnlyDictionary<FormulaVariable, IReadOnlyList<Entity>> Lists => this.lists;

    /// <summary>
    /// Gives a variable its value.
    /// </summary>
    /// <param name="variable">The variable, which stands for a single value.</param>
    /// <param name="value">The value.</param>
    /// <returns>These values.</returns>
    public FormulaValues Set(FormulaVariable variable, Entity value)
    {
        if (variable.Index is not null)
            throw new ArgumentException($"The variable {variable.Symbol} stands for a list of values.", nameof(variable));

        this.singleValues[variable] = value;
        return this;
    }

    /// <summary>
    /// Gives a variable which a sum runs over its values.
    /// </summary>
    /// <remarks>
    /// Their number decides how many terms the sum has, so the variable of its last index, such as n, needs no value.
    /// </remarks>
    /// <param name="variable">The variable, which stands for a list of values.</param>
    /// <param name="values">The values, one at least, the one at the first index of the sum first.</param>
    /// <returns>These values.</returns>
    public FormulaValues SetList(FormulaVariable variable, IReadOnlyList<Entity> values)
    {
        if (variable.Index is null)
            throw new ArgumentException($"The variable {variable.Symbol} stands for a single value.", nameof(variable));

        if (values.Count is 0)
            throw new ArgumentException($"The variable {variable.Symbol} needs one value at least.", nameof(values));

        this.lists[variable] = values;
        return this;
    }
}