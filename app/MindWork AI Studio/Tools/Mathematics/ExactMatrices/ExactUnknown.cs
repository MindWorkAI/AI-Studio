using AngouriMath;

namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// What an ExactRing computes with without looking into it.
/// </summary>
/// <param name="Expression">What it stands for, such as x, pi, or sin(1).</param>
/// <param name="Kind">What kind of value that is.</param>
public sealed record ExactUnknown(Entity Expression, ExactUnknownKind Kind)
{
    /// <summary>
    /// The unknown for an expression.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <returns>The unknown.</returns>
    public static ExactUnknown Of(Entity expression) => new(expression, expression switch
    {
        Entity.Constant => ExactUnknownKind.TRANSCENDENTAL_NUMBER,
        Entity.Variable => ExactUnknownKind.VARIABLE,
        _ when MathVariables.HasAny(expression) => ExactUnknownKind.FUNCTION,

        _ => ExactUnknownKind.NUMBER,
    });
}