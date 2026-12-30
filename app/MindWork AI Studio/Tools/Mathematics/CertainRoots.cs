using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// All roots of a polynomial as numbers whose digits are proved, and the values of other polynomials there.
/// </summary>
/// <remarks>
/// PolynomialRootFinder finds them. Call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="finder">Finds more digits when a value needs them.</param>
/// <param name="arithmetic">The arithmetic the polynomial belongs to.</param>
/// <param name="polynomial">The polynomial.</param>
/// <param name="unknown">The position of its variable in the ring.</param>
/// <param name="coefficients">Its coefficients, from the exponent 0 on.</param>
/// <param name="circles">The roots in their order.</param>
public sealed class CertainRoots(PolynomialRootFinder finder, ExactArithmetic arithmetic, ExactPolynomial polynomial, int unknown, IReadOnlyList<Entity> coefficients, RootCircles circles)
{
    /// <summary>
    /// The digits of the numbers. At least 20 of them are certain, and nearly always all.
    /// </summary>
    private const int DIGITS = 60;

    private RootCircles currentCircles = circles;

    /// <summary>
    /// The roots: the smaller real part first, and of two conjugates the one with the negative imaginary part.
    /// </summary>
    public IReadOnlyList<Entity.Number.Complex> Numbers { get; } = [..circles.Centers.Select((center, index) => center.WithCertainParts(circles.Radii[index])!.Value.ToNumber(DIGITS))];

    /// <summary>
    /// The values which another polynomial of the same variable has at the roots.
    /// </summary>
    /// <remarks>
    /// Its terms may nearly cancel each other. The largest entry of an eigenvector may be 10^40 times the smallest one, for example, and then only
    /// more digits tell the smallest one from 0.
    /// </remarks>
    /// <param name="value">The polynomial, whose denominator does not contain the variable.</param>
    /// <returns>A number for each root, in their order, or null when the digits of one of them stay uncertain.</returns>
    /// <exception cref="MathComputationException">A coefficient has no value.</exception>
    public IReadOnlyList<Entity.Number.Complex>? ValuesOf(ExactFraction value)
    {
        var coefficientsOfValue = finder.CoefficientsOf(value, unknown);
        while (true)
        {
            if (finder.Evaluate(coefficientsOfValue, this.currentCircles.Precision) is not { } evaluated)
                return null;

            var values = this.ValuesOf(evaluated);
            if (values.All(number => number is not null))
                return [..values.Select(number => number!.Value.ToNumber(DIGITS))];

            if (finder.FindMoreDigits(coefficients, this.currentCircles) is { } smaller)
            {
                this.currentCircles = smaller;
                continue;
            }

            // Rounding never tells a value which is 0. So when there are as many common roots as such values, all of them are 0:
            return this.CountCommonRoots(value.Numerator) == values.Count(number => number is null or { IsZero: true })
                ? [..values.Select(number => number is { } certain ? certain.ToNumber(DIGITS) : Entity.Number.Integer.Zero)]
                : null;
        }
    }

    /// <summary>
    /// The values of a polynomial at the centers of the circles, or null for one with too few certain digits.
    /// </summary>
    private ComplexFloat?[] ValuesOf(ComplexPolynomial evaluated)
    {
        var derivative = evaluated.Derivative;
        return [..this.currentCircles.Centers.Select(ValueAt)];

        ComplexFloat? ValueAt(ComplexFloat center, int index)
        {
            // A part which is left out moves the center by up to the radius. And while the slope grows from the center to the edge of the circle,
            // it does so by far less than twice:
            var number = center.WithCertainParts(this.currentCircles.Radii[index])!.Value;
            var distance = this.currentCircles.Radii[index] + ComplexFloat.SIZE_OF_FOUR;
            var rounding = evaluated.RoundingAt(number.Size);
            var change = double.IsNegativeInfinity(distance) ? distance : derivative.SizeOfTermsAt(number.Size) + distance;
            return evaluated.ValueAt(number).WithCertainParts(ComplexFloat.SumOfSizes(rounding, change));
        }
    }

    /// <summary>
    /// How many roots another polynomial has in common with this one; 0 also when it takes too much work to tell.
    /// </summary>
    private int CountCommonRoots(ExactPolynomial other)
    {
        var polynomials = new UnivariatePolynomials(arithmetic, unknown);
        if (polynomials.DegreeOf(other) == 0 || polynomial.Digits + other.Digits > MathLimits.MAX_FACTORED_DIGITS || new ModularPolynomials(arithmetic.Ring, unknown).HaveCommonRoot(polynomial, other) is false)
            return 0;

        try
        {
            return polynomials.DegreeOf(polynomials.CommonDivisorOf(polynomial, other));
        }
        catch (MathComputationException)
        {
            return 0;
        }
    }
}