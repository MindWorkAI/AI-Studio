using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// An equation of the first or second degree in a variable which occurs in none of its functions, such as p_1^2 = 1 + sin(p_2).
/// </summary>
/// <param name="Equation">The equation.</param>
/// <param name="Variable">The variable.</param>
/// <param name="Position">Its position in the ring.</param>
/// <param name="Coefficients">The coefficients of its powers, in ascending order.</param>
public sealed record VariableIsolation(FunctionEquation Equation, Entity.Variable Variable, int Position, IReadOnlyList<ExactPolynomial> Coefficients);