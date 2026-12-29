using AIStudio.Tools.Mathematics.ExactMatrices;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// An equation which gives the value of an unknown, such as a*x + y^2 = 1 with x = (1 - y^2) / a.
/// </summary>
/// <param name="Equation">The equation.</param>
/// <param name="Unknown">The position of the unknown in the ring.</param>
/// <param name="Coefficient">What the unknown is multiplied by, without any unknowns.</param>
/// <param name="Rest">The rest of the equation, without this unknown.</param>
public sealed record UnknownIsolation(ExactPolynomial Equation, int Unknown, ExactPolynomial Coefficient, ExactPolynomial Rest);