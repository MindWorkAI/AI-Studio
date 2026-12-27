using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// The real roots of negative numbers, such as (-8)^(1/3), which AngouriMath knows two values for.
/// </summary>
/// <remarks>
/// Where such a root is rational, simplifying gives the real one, -2, but evaluating with many digits gives the
/// principal one, 1 + sqrt(3) * i. The two must not be compared with each other.
/// </remarks>
public static class RealRoots
{
    /// <summary>
    /// Whether a part raises a negative number to a fraction with an odd denominator, such as 1/3.
    /// </summary>
    /// <param name="expression">The expression without variables.</param>
    /// <returns>True, when the expression holds such a root.</returns>
    public static bool OccurIn(Entity expression) => expression.Nodes.Any(node => node is Entity.Powf power && IsRealRoot(power));

    /// <summary>
    /// Writes each of these roots with the root of a positive number, which has only one value, e.g., (-8)^(1/3) as -(8^(1/3)).
    /// </summary>
    /// <param name="expression">The expression without variables.</param>
    /// <returns>The expression, in which every such root has its real value.</returns>
    public static Entity WithPositiveBases(Entity expression) => expression.Replace(node =>
    {
        if (node is not Entity.Powf power || !IsRealRoot(power))
            return node;

        var root = MathS.Pow(-power.Base, power.Exponent);
        return FactorsOfTwo((Entity.Number.Rational)power.Exponent.Evaled) > 0 ? root : -root;
    });

    private static bool IsRealRoot(Entity.Powf power) => power.Exponent.Evaled is Entity.Number.Rational exponent and not Entity.Number.Integer
        && FactorsOfTwo(exponent) >= 0
        && power.Base.Evaled is Entity.Number.Real { EDecimal.IsNegative: true };

    /// <summary>
    /// How often a fraction in lowest terms can be divided by 2: more than 0 when its numerator is even, less when its denominator is.
    /// </summary>
    /// <remarks>
    /// Reducing the fraction for that would take minutes for a denominator such as 10^600.
    /// </remarks>
    private static long FactorsOfTwo(Entity.Number.Rational fraction) => fraction.ERational.Numerator.Abs().GetLowBitAsInt64() - fraction.ERational.Denominator.GetLowBitAsInt64();
}