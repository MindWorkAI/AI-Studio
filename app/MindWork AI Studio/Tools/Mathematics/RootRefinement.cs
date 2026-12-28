using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Turns approximations of the roots of a polynomial into decimals which are certain.
/// </summary>
/// <remarks>
/// A formula with roots of complex numbers is a poor source of decimals: rounding decides which of two conjugates it gives, so two
/// evaluations may give both. Here, it only says where to look. The method of Newton brings the number closer, and the polynomial with
/// its derivative says how far away a root can be at most: the degree times their quotient. When these circles around all numbers lie
/// apart from each other, each of them has exactly one root in it, and none is missing.<br/><br/>
/// Call it inside a computation of MathComputationService.
/// </remarks>
public static class RootRefinement
{
    /// <summary>
    /// The precision of the arithmetic.
    /// </summary>
    private const int PRECISION = 100;

    /// <summary>
    /// How many digits of each coefficient have to be certain.
    /// </summary>
    private const int COEFFICIENT_DIGITS = 80;

    /// <summary>
    /// The most digits a coefficient is computed with. Its terms may be far larger than their sum, such as numbers with 75 digits times different roots.
    /// </summary>
    private const int MAX_COEFFICIENT_DIGITS = 640;

    /// <summary>
    /// How often a number is brought closer. A formula with 60 digits takes one or two steps.
    /// </summary>
    private const int MAX_STEPS = 10;

    private static readonly EContext CONTEXT = EContext.ForPrecision(PRECISION);

    /// <summary>
    /// What rounding may add to the value of the polynomial, measured against the sum of the sizes of its terms.
    /// </summary>
    private static readonly EDecimal ROUNDING = EDecimal.Create(1, 5 - COEFFICIENT_DIGITS);

    /// <summary>
    /// How close a root has to be, measured against the real and the imaginary part of the number: far closer than the digits which are shown.
    /// </summary>
    private static readonly EDecimal TOLERANCE = EDecimal.Create(1, -45);

    /// <summary>
    /// How small the value of a polynomial at a root may be, measured against its terms, before it is taken for 0. The digits of any other value are certain.
    /// </summary>
    private static readonly EDecimal SMALLEST_VALUE = EDecimal.Create(1, -25);

    /// <summary>
    /// Evaluates the coefficients of a polynomial until their digits are certain.
    /// </summary>
    /// <param name="coefficients">The coefficients without variables, from the exponent 0 on.</param>
    /// <param name="token">The cancellation token of the computation.</param>
    /// <returns>The numbers, or null when the digits of one of them stay uncertain.</returns>
    /// <exception cref="MathComputationException">A coefficient has no value.</exception>
    public static IReadOnlyList<Entity.Number.Complex>? NumbersOf(IReadOnlyList<Entity> coefficients, CancellationToken token)
    {
        var numbers = new List<Entity.Number.Complex>(coefficients.Count);
        foreach (var coefficient in coefficients)
        {
            if (NumberOf(coefficient) is not { } number)
                return null;

            numbers.Add(number);
        }

        return numbers;

        Entity.Number.Complex? NumberOf(Entity coefficient)
        {
            for (var digits = COEFFICIENT_DIGITS; digits <= MAX_COEFFICIENT_DIGITS; digits *= 2)
                if (NumericEvaluator.Evaluate(coefficient, digits, token) is var number && number.Digits >= COEFFICIENT_DIGITS)
                    return number.Value;

            return null;
        }
    }

    /// <summary>
    /// Turns the coefficients of a polynomial into short integers, which leaves its roots about where they are.
    /// </summary>
    /// <param name="coefficients">The coefficients, as NumbersOf returned them.</param>
    /// <param name="digits">How many digits the largest integer has.</param>
    /// <returns>The integers, or complex numbers made of them.</returns>
    public static IReadOnlyList<Entity.Number.Complex> Shortened(IReadOnlyList<Entity.Number.Complex> coefficients, int digits)
    {
        var factor = EDecimal.Create(1, digits).Divide(coefficients.Select(SizeOf).Aggregate(EDecimal.Max), CONTEXT);
        return [..coefficients.Select(coefficient => Entity.Number.Complex.Create(IntegerOf(coefficient.RealPart), IntegerOf(coefficient.ImaginaryPart)))];

        Entity.Number.Integer IntegerOf(Entity.Number.Real part) => Entity.Number.Integer.Create(part.EDecimal.Multiply(factor, CONTEXT).ToEInteger());
    }

    /// <summary>
    /// Finds the roots next to some approximations.
    /// </summary>
    /// <param name="coefficients">The coefficients of the polynomial, as NumbersOf returned them. The last one is not 0.</param>
    /// <param name="approximations">As many numbers as the polynomial has roots.</param>
    /// <param name="token">The cancellation token of the computation.</param>
    /// <returns>All roots, the smaller real part first, and of two conjugates the one with the negative imaginary part. Null, when they stay uncertain.</returns>
    public static IReadOnlyList<Entity.Number.Complex>? Refine(IReadOnlyList<Entity.Number.Complex> coefficients, IReadOnlyList<Entity.Number.Complex> approximations, CancellationToken token)
    {
        Entity[] polynomial = [..coefficients];
        Entity[] derivative = [..polynomial.Skip(1).Select((coefficient, index) => At(coefficient * (index + 1)))];
        var circles = new List<KeyValuePair<Entity.Number.Complex, EDecimal>>();
        foreach (var approximation in approximations)
        {
            token.ThrowIfCancellationRequested();
            if (CircleNextTo(approximation, polynomial, derivative) is not { } circle || circles.Any(other => !AreApart(circle, other)))
                return null;

            circles.Add(circle);
        }

        // The real parts of two conjugates may differ by their rounding:
        var context = EContext.ForPrecision(PRECISION / 3);
        return [..circles
            .Select(circle => WithoutRounding(circle.Key, circle.Value))
            .OrderBy(number => number.RealPart.EDecimal.RoundToPrecision(context))
            .ThenBy(number => number.ImaginaryPart.EDecimal)];
    }

    /// <summary>
    /// The value which another polynomial has at a root.
    /// </summary>
    /// <param name="coefficients">The coefficients of the polynomial, as NumbersOf returned them.</param>
    /// <param name="root">The root, as Refine returned it.</param>
    /// <returns>The value. A part of it which may be nothing but rounding is 0.</returns>
    public static Entity.Number.Complex ValueAt(IReadOnlyList<Entity.Number.Complex> coefficients, Entity.Number.Complex root) => WithoutRounding(At(ValueOf(coefficients, root)), SizeOfTerms(coefficients, root).Multiply(SMALLEST_VALUE, CONTEXT));

    /// <summary>
    /// Brings a number close to a root, and says how far away it may still be.
    /// </summary>
    private static KeyValuePair<Entity.Number.Complex, EDecimal>? CircleNextTo(Entity.Number.Complex number, IReadOnlyList<Entity> polynomial, IReadOnlyList<Entity> derivative)
    {
        for (var step = 0; step < MAX_STEPS; step++)
        {
            var value = At(ValueOf(polynomial, number));
            var slope = At(ValueOf(derivative, number));
            if (!IsFinite(value) || !IsFinite(slope) || SizeOf(slope).IsZero)
                return null;

            // The size of a number is the sum of both parts, which is up to 1.42 times its distance from 0:
            var radius = SizeOf(value).Add(SizeOfTerms(polynomial, number).Multiply(ROUNDING, CONTEXT), CONTEXT).Multiply(EDecimal.FromInt32(2 * derivative.Count), CONTEXT).Divide(SizeOf(slope), CONTEXT);
            if (IsCertain(number.RealPart.EDecimal, radius) && IsCertain(number.ImaginaryPart.EDecimal, radius) && radius.CompareTo(SizeOf(number).Multiply(TOLERANCE, CONTEXT)) <= 0)
                return KeyValuePair.Create(number, radius);

            number = At(number - (Entity)value / slope);
        }

        return null;
    }

    /// <summary>
    /// The value of a polynomial, with as few multiplications as possible.
    /// </summary>
    private static Entity ValueOf(IReadOnlyList<Entity> coefficients, Entity number) => coefficients.Reverse().Aggregate((sum, coefficient) => sum * number + coefficient);

    /// <summary>
    /// The sum of the sizes of all terms of a polynomial, which its value may be far smaller than.
    /// </summary>
    private static EDecimal SizeOfTerms(IReadOnlyList<Entity> coefficients, Entity.Number.Complex number) => coefficients.Reverse().Aggregate(EDecimal.Zero, (sum, coefficient) => sum.Multiply(SizeOf(number), CONTEXT).Add(SizeOf(At(coefficient)), CONTEXT));

    /// <summary>
    /// Whether a part of a number has its digits, or is nothing but rounding.
    /// </summary>
    private static bool IsCertain(EDecimal part, EDecimal radius) => part.Abs().CompareTo(radius) <= 0 || radius.CompareTo(part.Abs().Multiply(TOLERANCE, CONTEXT)) <= 0;

    private static bool AreApart(KeyValuePair<Entity.Number.Complex, EDecimal> first, KeyValuePair<Entity.Number.Complex, EDecimal> second) =>
        NumericCheck.DistanceBetween(first.Key, second.Key, CONTEXT).CompareTo(first.Value.Add(second.Value, CONTEXT).Multiply(EDecimal.FromInt32(8), CONTEXT)) > 0;

    /// <summary>
    /// The number without a part as small as its uncertainty. Of a polynomial with real coefficients, a root this close to the real numbers is one, since its conjugate would be in the same circle.
    /// </summary>
    private static Entity.Number.Complex WithoutRounding(Entity.Number.Complex number, EDecimal radius)
    {
        using var withoutDowncasting = MathS.Settings.DowncastingEnabled.Set(false);
        return Entity.Number.Complex.Create(Part(number.RealPart.EDecimal), Part(number.ImaginaryPart.EDecimal));

        EDecimal Part(EDecimal part) => part.Abs().CompareTo(radius) <= 0 ? EDecimal.Zero : part;
    }

    private static Entity.Number.Complex At(Entity expression) => NumericEvaluator.EvaluateAt(expression, PRECISION);

    private static EDecimal SizeOf(Entity.Number.Complex number) => NumericCheck.DistanceBetween(number, Entity.Number.Integer.Zero, CONTEXT);

    private static bool IsFinite(Entity.Number.Complex number) => number.RealPart.EDecimal.IsFinite && number.ImaginaryPart.EDecimal.IsFinite;
}