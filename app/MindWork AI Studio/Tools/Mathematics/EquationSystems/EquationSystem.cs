using AngouriMath;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// Equations which hold together, and the unknowns they are to be solved for.
/// </summary>
/// <param name="Equations">The equations, in the order of the model. Both sides of each are single numbers or formulas for them.</param>
/// <param name="Unknowns">The unknowns, in the order of the model. Each of them occurs in an equation, and none is there twice.</param>
public sealed record EquationSystem(IReadOnlyList<Entity.Equalsf> Equations, IReadOnlyList<Entity.Variable> Unknowns)
{
    /// <summary>
    /// All equations as a single statement.
    /// </summary>
    public Entity Statement => this.Equations.Aggregate<Entity>((all, equation) => new Entity.Andf(all, equation));

    /// <summary>
    /// The variables which are no unknowns, in the order of their names. They count as given.
    /// </summary>
    public IReadOnlyList<Entity.Variable> GivenVariables => [..MathVariables.FreeIn(this.Statement).Except(this.Unknowns)];

    /// <summary>
    /// The left and the right side of every equation.
    /// </summary>
    public IEnumerable<Entity> Sides => this.Equations.SelectMany(equation => new[] { equation.Left, equation.Right });
}