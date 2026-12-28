using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// A sine, cosine, tangent, or cotangent in an equation, whose angle is a multiple of the variable, apart from a constant.
/// </summary>
/// <param name="Position">The position of the function in the ring.</param>
/// <param name="Function">The function.</param>
/// <param name="Factor">What the variable is multiplied by in its angle.</param>
public sealed record AngleUnknown(int Position, Entity Function, ExactFraction Factor)
{
    /// <summary>
    /// Whether the function is the quotient of a sine and a cosine.
    /// </summary>
    public bool IsQuotient => this.Function is Entity.Tanf or Entity.Cotanf;
}