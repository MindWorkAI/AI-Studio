using AngouriMath;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// One of the cases which are left once the functions of a system have values, such as sin(p_1) = 1/2 with x = p_1.
/// </summary>
/// <param name="Equations">The equations which still have to hold. Each has a function on its left side, or a polynomial.</param>
/// <param name="Values">The values of the unknowns.</param>
/// <param name="NonZeroValues">What must not be 0 for the case to hold.</param>
/// <param name="Conditions">What else has to hold.</param>
/// <param name="Indices">The indices of the families which the values belong to.</param>
public sealed record FunctionCase(IReadOnlyList<Entity.Equalsf> Equations, IReadOnlyList<Entity> Values, IReadOnlyList<Entity> NonZeroValues, IReadOnlyList<Entity> Conditions, IReadOnlyList<SolutionIndex> Indices)
{
    /// <summary>
    /// The same case without one of its equations.
    /// </summary>
    /// <param name="equation">The equation.</param>
    /// <returns>The case.</returns>
    public FunctionCase Without(Entity.Equalsf equation) => this with { Equations = [..this.Equations.Where(other => !ReferenceEquals(other, equation))] };

    /// <summary>
    /// Puts a value in the place of a variable, wherever it occurs.
    /// </summary>
    /// <param name="variable">The variable.</param>
    /// <param name="value">Its value.</param>
    /// <returns>The case.</returns>
    public FunctionCase Insert(Entity.Variable variable, Entity value)
    {
        return this with
        {
            Equations = [..this.Equations.Select(equation => new Entity.Equalsf(Replace(equation.Left), Replace(equation.Right)))],
            Values = [..this.Values.Select(Replace)],
            NonZeroValues = [..this.NonZeroValues.Select(Replace)],
            Conditions = [..this.Conditions.Select(Replace)],
        };

        Entity Replace(Entity expression) => expression.Substitute(variable, value);
    }
}