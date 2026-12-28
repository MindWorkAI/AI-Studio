using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// An equation of a FunctionCase which does not hold for all values of its variables.
/// </summary>
/// <param name="Source">The equation of the case.</param>
/// <param name="Equation">The same equation without whole periods, which change nothing.</param>
/// <param name="Polynomial">What has to be 0, in which each function is an unknown of the ring.</param>
/// <param name="Variables">The variables whose values are not known yet.</param>
public sealed record FunctionEquation(Entity.Equalsf Source, Entity.Equalsf Equation, ExactPolynomial Polynomial, IReadOnlyList<Entity.Variable> Variables);