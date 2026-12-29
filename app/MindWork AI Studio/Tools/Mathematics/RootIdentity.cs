using System.Numerics;

using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Proves that expressions with square roots, or with i, are 0.
/// </summary>
/// <remarks>
/// IdentityProver sees sqrt(33) as a value nobody knows anything about. So this proof writes an expression as a + b * sqrt(33), from its
/// innermost parts outward, where sqrt(33)^2 is 33. When a and b are both 0, so is the expression. That takes one root after the
/// other, until an identity of fractions is left for RationalIdentity.<br/><br/>
/// Call it inside a computation of MathComputationService.
/// </remarks>
public static class RootIdentity
{
    /// <summary>
    /// The most roots an expression may have, i among them. Each of them makes the identity with variables several times as long.
    /// </summary>
    private const int MAX_ROOTS = 4;

    /// <summary>
    /// The most parts an identity may have, which grow with its powers and its roots.
    /// </summary>
    private const double MAX_SIZE = 20_000;

    private static readonly Entity ZERO = Entity.Number.Integer.Zero;

    private static readonly Entity ONE = Entity.Number.Integer.One;

    private static readonly Entity MINUS_ONE = Entity.Number.Integer.Create(-1);

    private static readonly Entity.Number.Rational HALF = (Entity.Number.Rational)(ONE / 2).InnerSimplified;

    /// <summary>
    /// Tries to prove that an expression is 0.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <returns>True when it is. False says nothing: there can be no root in the expression, or too many of them, or one inside of another.</returns>
    public static bool IsProvedZero(Entity expression)
    {
        Entity.Powf[] roots = [..expression.Nodes.OfType<Entity.Powf>().Where(IsSquareRoot).Distinct()];
        var hasImaginary = expression.Nodes.Any(IsImaginary);
        if (roots.Length + (hasImaginary ? 1 : 0) is 0 or > MAX_ROOTS || roots.Any(root => root.Base.Nodes.Any(node => IsImaginary(node) || node is Entity.Powf power && IsSquareRoot(power))))
            return false;

        // Without i, all numbers left are real, so it goes first:
        return IsZero(expression, hasImaginary ? [MathS.i, ..roots] : [..roots]);
    }

    private static bool IsZero(Entity expression, ReadOnlySpan<Entity> roots)
    {
        if (roots.IsEmpty)
            return RationalIdentity.Decide(expression, ZERO).Verdict is IdentityVerdict.PROVED;

        return Split(expression, roots[0]) is { } parts && IsZero(parts.Rest, roots[1..]) && IsZero(parts.Factor, roots[1..]);
    }

    /// <summary>
    /// Writes an expression as a + b * r.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <param name="root">The root r.</param>
    /// <returns>The parts, or null when they get too large or have no value.</returns>
    private static RootParts? Split(Entity expression, Entity root)
    {
        if (expression.Equals(root))
            return new(ZERO, ONE, 1);

        var square = root is Entity.Powf(var powerBase, _) ? powerBase : MINUS_ONE;
        var parts = expression switch
        {
            Entity.Number.Complex number and not Entity.Number.Real => new(number.RealPart, number.ImaginaryPart, 1),
            Entity.Sumf(var left, var right) => Both(left, right, (first, second) => new(Add(first.Rest, second.Rest), Add(first.Factor, second.Factor), first.Size + second.Size)),
            Entity.Minusf(var left, var right) => Both(left, right, (first, second) => new(Subtract(first.Rest, second.Rest), Subtract(first.Factor, second.Factor), first.Size + second.Size)),
            Entity.Mulf(var left, var right) => Both(left, right, Times),
            Entity.Divf(var left, var right) => Both(left, right, DividedBy),
            Entity.Powf(var left, Entity.Number.Integer exponent) when !exponent.EInteger.IsZero && exponent.EInteger.Abs().CompareTo(MathLimits.MAX_IDENTITY_POINTS) <= 0 => Power(Split(left, root), exponent.EInteger.ToInt32Checked()),

            // As for RationalIdentity, any other part is a value nobody knows anything about, even with the root inside:
            _ => new RootParts(expression, ZERO, expression.Nodes.Count()),
        };

        return parts is { Size: <= MAX_SIZE } ? parts : null;

        RootParts? Both(Entity left, Entity right, Func<RootParts, RootParts, RootParts?> combine) => Split(left, root) is { } first && Split(right, root) is { } second ? combine(first, second) : null;

        RootParts Times(RootParts first, RootParts second) => new(
            Add(Multiply(first.Rest, second.Rest), Multiply(square, Multiply(first.Factor, second.Factor))),
            Add(Multiply(first.Rest, second.Factor), Multiply(first.Factor, second.Rest)),
            IsNumber(first) && IsNumber(second) ? 1 : 2 * (first.Size + second.Size));

        // Times c - d * r, the divisor c + d * r has no root anymore:
        RootParts? DividedBy(RootParts dividend, RootParts divisor)
        {
            var product = Times(dividend, divisor with { Factor = Subtract(ZERO, divisor.Factor) });
            var norm = Times(divisor, divisor with { Factor = Subtract(ZERO, divisor.Factor) });
            return Divide(product.Rest, norm.Rest) is { } rest && Divide(product.Factor, norm.Rest) is { } factor ? new(rest, factor, product.Size + 2 * norm.Size) : null;
        }

        RootParts? Power(RootParts? value, int exponent)
        {
            if (value is null)
                return null;

            RootParts? result = null;
            for (var rest = Math.Abs(exponent); rest > 0; rest >>= 1)
            {
                if ((rest & 1) == 1)
                    result = result is null ? value : Times(result, value);

                if (value.Size > MAX_SIZE || result?.Size > MAX_SIZE)
                    return null;

                if (rest > 1)
                    value = Times(value, value);
            }

            return exponent > 0 ? result : DividedBy(new(ONE, ZERO, 1), result!);
        }
    }

    // Numbers are computed right away, so that an equation without variables stays small:

    private static Entity Add(Entity left, Entity right) => (left, right) switch
    {
        (Entity.Number.Rational first, Entity.Number.Rational second) => NumberOf(first.ERational.Add(second.ERational)),
        (Entity.Number.Rational { ERational.IsZero: true }, _) => right,
        (_, Entity.Number.Rational { ERational.IsZero: true }) => left,
        _ => left + right,
    };

    private static Entity Subtract(Entity left, Entity right) => right is Entity.Number.Rational number ? Add(left, NumberOf(number.ERational.Negate())) : left - right;

    private static Entity Multiply(Entity left, Entity right) => (left, right) switch
    {
        (Entity.Number.Rational first, Entity.Number.Rational second) => NumberOf(first.ERational.Multiply(second.ERational)),
        (Entity.Number.Rational { ERational.IsZero: true }, _) or (_, Entity.Number.Rational { ERational.IsZero: true }) => ZERO,
        _ => left * right,
    };

    private static Entity? Divide(Entity left, Entity right) => (left, right) switch
    {
        (_, Entity.Number.Rational { ERational.IsZero: true }) => null,
        (Entity.Number.Rational first, Entity.Number.Rational second) => NumberOf(first.ERational.Divide(second.ERational)),
        _ => left / right,
    };

    private static Entity NumberOf(ERational value)
    {
        var denominator = value.Denominator.ToBigInteger();
        var numerator = value.Numerator.ToBigInteger();
        return ExactWriter.NumberOf(denominator.Sign < 0 ? -numerator : numerator, BigInteger.Abs(denominator));
    }

    private static bool IsNumber(RootParts parts) => parts is { Rest: Entity.Number, Factor: Entity.Number };

    private static bool IsSquareRoot(Entity.Powf power) => HALF.Equals(power.Exponent.InnerSimplified);

    private static bool IsImaginary(Entity node) => node is Entity.Number.Complex and not Entity.Number.Real;
}