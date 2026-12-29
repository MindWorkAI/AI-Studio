using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Estimates how much work an expression is, from its form alone.
/// </summary>
/// <remarks>
/// It bounds what the tools simplify and prove: a size instead of a time, so that the same question gets the same
/// answer on every computer.
/// </remarks>
public static class ExpressionSize
{
    /// <summary>
    /// The size at which counting stops, so that the sizes of many expressions add up without overflow.
    /// </summary>
    private const int MAX_COUNTED = 1_000_000;

    /// <summary>
    /// The size of an expression: its numbers, variables, and operations, and what its powers and products expand to.
    /// </summary>
    /// <remarks>
    /// A power with variables counts its exponent as well, and a product of two sums the terms it expands to, since that
    /// is what simplifying and proving take on: (x + 1)^50 has five nodes, but takes as long as a product of fifty factors.
    /// </remarks>
    /// <param name="expression">The expression.</param>
    /// <returns>The size.</returns>
    public static long Of(Entity expression) => expression.Nodes.Sum(node => 1L + node switch
    {
        Entity.Powf(var powerBase, Entity.Number.Integer exponent) when MathVariables.HasAny(powerBase) => CountOf(exponent.EInteger.Abs()),
        Entity.Mulf(var left, var right) when TermsOf(left) is > 1 and var leftTerms && TermsOf(right) is > 1 and var rightTerms => Math.Min(leftTerms * rightTerms, MAX_COUNTED),

        _ => 0,
    });

    /// <summary>
    /// How many digits the longest number of an expression has; the numerator and the denominator of a fraction count on their own.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <returns>The number of digits, or 1 without a rational number.</returns>
    public static long LongestNumberOf(Entity expression) => expression.Nodes.OfType<Entity.Number.Rational>()
        .Select(number => Math.Max(number.ERational.Numerator.Abs().GetDigitCountAsInt64(), number.ERational.Denominator.GetDigitCountAsInt64()))
        .DefaultIfEmpty(1)
        .Max();

    /// <summary>
    /// How many terms an expression has once its products of sums are expanded.
    /// </summary>
    private static long TermsOf(Entity expression) => expression switch
    {
        Entity.Sumf(var left, var right) => Math.Min(TermsOf(left) + TermsOf(right), MAX_COUNTED),
        Entity.Minusf(var left, var right) => Math.Min(TermsOf(left) + TermsOf(right), MAX_COUNTED),
        Entity.Mulf(var left, var right) => Math.Min(TermsOf(left) * TermsOf(right), MAX_COUNTED),
        Entity.Divf(var numerator, _) => TermsOf(numerator),

        _ => 1,
    };

    private static int CountOf(EInteger exponent) => exponent.CompareTo(MAX_COUNTED) > 0 ? MAX_COUNTED : exponent.ToInt32Checked();
}