using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Finds the decimals of all roots of a polynomial, whether there is a formula for them or not, and proves their digits.
/// </summary>
/// <remarks>
/// Newton's method alone would not do: from two starting points, it may well run into the same root and miss another one. The method of Aberth
/// improves all numbers at once, and lets each of them push the other ones away.<br/><br/>
/// The proof does not depend on how the numbers were found. For a polynomial p of degree n, the circle around z with the radius n * |p(z) / p'(z)|
/// holds at least one root. When none of the n circles touches another one, each of them holds exactly one root, and no root is missing. A root
/// which occurs several times has no such circles, so the roots have to be different.<br/><br/>
/// The formulas for the third and the fourth degree are not needed: they take longer, and their digits would have to be proved as well.<br/><br/>
/// Make one for each call of a tool, since its limit holds for all polynomials together, and call it inside a computation of
/// MathComputationService.
/// </remarks>
/// <param name="arithmetic">The arithmetic the polynomials belong to.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class PolynomialRootFinder(ExactArithmetic arithmetic, CancellationToken token)
{
    /// <summary>
    /// The digits to compute with, one after the other, until all roots are certain.
    /// </summary>
    /// <remarks>
    /// The first ones suffice for nearly every polynomial. The roots of 10^200 * (x - 1)^20 - 2 lie so close together that they take the last ones.
    /// </remarks>
    private static readonly int[] PRECISIONS = [100, 200, 400];

    /// <summary>
    /// How long a multiplication takes with each of these precisions, compared to the first one.
    /// </summary>
    private static readonly int[] COSTS = [1, 3, 6];

    /// <summary>
    /// The most digits a coefficient is evaluated with. Its terms may be far larger than their sum, such as numbers with 75 digits times different roots.
    /// </summary>
    private const int MAX_COEFFICIENT_DIGITS = 800;

    /// <summary>
    /// How often a number is improved with one precision. Most polynomials take ten to twenty steps, and only roots close together take more.
    /// </summary>
    private const int MAX_STEPS = 200;

    /// <summary>
    /// Turns the starting points, so that they are not each other's conjugates. Those would stay conjugates, and never find two real roots.
    /// </summary>
    private const double ANGLE_OF_FIRST_POINT = 0.7;

    /// <summary>
    /// The roots which were looked for already. An answer may need them several times, and each time costs the same work.
    /// </summary>
    private readonly Dictionary<KeyValuePair<int, ExactPolynomial>, CertainRoots?> known = [];

    private int remainingWork = MathLimits.MAX_ROOT_WORK;

    /// <summary>
    /// Finds all roots of a polynomial.
    /// </summary>
    /// <param name="polynomial">The polynomial without variables other than its own, whose roots are different. It has at least one root.</param>
    /// <param name="unknown">The position of its variable in the ring.</param>
    /// <returns>The roots, or null when their digits stay uncertain, or when the polynomial exceeds MathLimits.MAX_ROOT_DEGREE or the call MathLimits.MAX_ROOT_WORK.</returns>
    /// <exception cref="MathComputationException">A coefficient has no value.</exception>
    public CertainRoots? Find(ExactPolynomial polynomial, int unknown)
    {
        var key = KeyValuePair.Create(unknown, polynomial);
        if (this.known.TryGetValue(key, out var roots))
            return roots;

        return this.known[key] = this.Search(polynomial, unknown);
    }

    private CertainRoots? Search(ExactPolynomial polynomial, int unknown)
    {
        if (new UnivariatePolynomials(arithmetic, unknown).DegreeOf(polynomial) > MathLimits.MAX_ROOT_DEGREE)
            return null;

        ComplexFloat[]? centers = null;
        var coefficients = this.CoefficientsOf(ExactFraction.Of(polynomial), unknown);
        for (var precision = 0; precision < PRECISIONS.Length; precision++)
        {
            if (this.Evaluate(coefficients, precision) is not { } evaluated)
                return null;

            centers ??= StartingPointsOf(evaluated);
            if (this.Approach(evaluated, centers, precision) is not { } radii)
                return null;

            if (AreCertain(centers, radii, evaluated.Bits))
                return new(this, arithmetic, polynomial, unknown, coefficients, Sorted(new(precision, centers, radii)));
        }

        return null;
    }

    /// <summary>
    /// Says why there are no roots, as an issue of the result which begins with what the polynomial belongs to.
    /// </summary>
    /// <param name="polynomial">The polynomial which Find has no roots for.</param>
    /// <param name="unknown">The position of its variable in the ring.</param>
    /// <returns>The reason.</returns>
    public string DescribeMissingRoots(ExactPolynomial polynomial, int unknown) => new UnivariatePolynomials(arithmetic, unknown).DegreeOf(polynomial) is > MathLimits.MAX_ROOT_DEGREE and var degree
        ? $"the polynomial has degree {degree}, but the tool finds the roots of polynomials up to degree {MathLimits.MAX_ROOT_DEGREE}, so there are neither values nor decimals for them."
        : "the tool could not find the roots of the polynomial with certain digits, so there are neither values nor decimals for them.";

    /// <summary>
    /// The coefficients of a polynomial as expressions.
    /// </summary>
    /// <param name="value">The polynomial, whose denominator does not contain the unknown.</param>
    /// <param name="unknown">The position of the unknown in the ring.</param>
    /// <returns>The coefficients, from the exponent 0 on.</returns>
    internal IReadOnlyList<Entity> CoefficientsOf(ExactFraction value, int unknown) => value.Numerator.IsZero
        ? [Entity.Number.Integer.Zero]
        : [..value.Numerator.CoefficientsOf(unknown).Select(coefficient => arithmetic.Writer.Write(arithmetic.Fractions.Of(coefficient, value.Denominator)))];

    /// <summary>
    /// Evaluates the coefficients of a polynomial until their digits are certain.
    /// </summary>
    /// <param name="coefficients">The coefficients without variables, from the exponent 0 on.</param>
    /// <param name="precision">Which precision to evaluate them for.</param>
    /// <returns>The polynomial, or null when the digits of a coefficient stay uncertain.</returns>
    /// <exception cref="MathComputationException">A coefficient has no value.</exception>
    internal ComplexPolynomial? Evaluate(IReadOnlyList<Entity> coefficients, int precision)
    {
        var digits = PRECISIONS[precision];
        var bits = ComplexPolynomial.BitsOf(digits);
        var numbers = new List<ComplexFloat>(coefficients.Count);
        foreach (var coefficient in coefficients)
        {
            token.ThrowIfCancellationRequested();
            if (NumberOf(coefficient) is not { } number)
                return null;

            numbers.Add(number);
        }

        return new(numbers, digits);

        ComplexFloat? NumberOf(Entity coefficient)
        {
            for (var tried = digits; tried <= MAX_COEFFICIENT_DIGITS; tried *= 2)
                if (NumericEvaluator.Evaluate(coefficient, tried, token) is var number && number.Digits >= digits)
                    return ComplexFloat.Of(number.Value, bits);

            return null;
        }
    }

    /// <summary>
    /// Finds more digits of the same roots.
    /// </summary>
    /// <param name="coefficients">The coefficients of their polynomial.</param>
    /// <param name="circles">What is known about the roots.</param>
    /// <returns>Smaller circles around the same roots in the same order, or null when there are no more digits.</returns>
    internal RootCircles? FindMoreDigits(IReadOnlyList<Entity> coefficients, RootCircles circles)
    {
        var precision = circles.Precision + 1;
        if (precision == PRECISIONS.Length || this.Evaluate(coefficients, precision) is not { } polynomial)
            return null;

        ComplexFloat[] centers = [..circles.Centers];
        if (this.Approach(polynomial, centers, precision) is not { } radii || !AreCertain(centers, radii, polynomial.Bits))
            return null;

        // The former circles are far apart, so a circle which has at most the size of a former one, and its center within it, holds the same root:
        var areTheSame = centers.Index().All(pair => radii[pair.Index] <= circles.Radii[pair.Index] && pair.Item.Minus(circles.Centers[pair.Index], polynomial.Bits).Size <= circles.Radii[pair.Index]);
        return areTheSame ? new(precision, centers, radii) : null;
    }

    /// <summary>
    /// Numbers on circles which have about the size of the roots, since these may be of very different sizes.
    /// </summary>
    /// <remarks>
    /// The circles come from the Newton polygon, i.e., from the upper hull of the points (exponent, size of the coefficient): each of its edges
    /// stands for as many roots as it covers exponents, and its slope tells their size.
    /// </remarks>
    private static ComplexFloat[] StartingPointsOf(ComplexPolynomial polynomial)
    {
        var sizes = polynomial.Sizes;
        var corners = new List<int>();
        for (var exponent = 0; exponent < sizes.Count; exponent++)
        {
            if (double.IsNegativeInfinity(sizes[exponent]))
                continue;

            while (corners.Count > 1 && !IsAbove(corners[^2], corners[^1], exponent))
                corners.RemoveAt(corners.Count - 1);

            corners.Add(exponent);
        }

        // As many roots as there are exponents below the first corner are 0, as the numbers of a new array are:
        var points = new ComplexFloat[polynomial.Degree];
        foreach (var (edge, (from, to)) in corners.Zip(corners.Skip(1)).Index())
        {
            var size = (sizes[from] - sizes[to]) / (to - from);
            for (var exponent = from; exponent < to; exponent++)
                points[exponent] = ComplexFloat.FromPolar(size, 2 * Math.PI * ((double)(exponent - from) / (to - from) + (double)edge / polynomial.Degree) + ANGLE_OF_FIRST_POINT);
        }

        return points;

        // Whether the point in the middle lies above the line between the other two:
        bool IsAbove(int left, int middle, int right) => (sizes[middle] - sizes[left]) * (right - left) > (sizes[right] - sizes[left]) * (middle - left);
    }

    /// <summary>
    /// Improves the numbers until the polynomial is nothing but rounding there.
    /// </summary>
    /// <param name="polynomial">The polynomial.</param>
    /// <param name="centers">As many numbers as the polynomial has roots, which are replaced by better ones.</param>
    /// <param name="precision">Which precision the polynomial has.</param>
    /// <returns>For each number, the size of the radius of a circle with a root in it, or null when the call exceeds its limit. The radius is infinite where there is none.</returns>
    private double[]? Approach(ComplexPolynomial polynomial, ComplexFloat[] centers, int precision)
    {
        var bits = polynomial.Bits;
        var derivative = polynomial.Derivative;
        var radii = new double[centers.Length];
        Array.Fill(radii, double.PositiveInfinity);
        var isSettled = new bool[centers.Length];
        for (var step = 0; step < MAX_STEPS && isSettled.Contains(false); step++)
        {
            token.ThrowIfCancellationRequested();
            for (var index = 0; index < centers.Length; index++)
            {
                if (isSettled[index])
                    continue;

                this.remainingWork -= polynomial.Degree * COSTS[precision];
                if (this.remainingWork < 0)
                    return null;

                var center = centers[index];
                var value = polynomial.ValueAt(center);
                var slope = derivative.ValueAt(center);
                var rounding = polynomial.RoundingAt(center.Size);
                if (value.Size <= rounding)
                {
                    isSettled[index] = true;

                    // Half of the slope is certain when its rounding is at most the other half:
                    if (slope.Size > derivative.RoundingAt(center.Size) + 1)
                        radii[index] = Math.Log2(polynomial.Degree) + ComplexFloat.SumOfSizes(value.Size, rounding) - (slope.Size - 1);

                    continue;
                }

                var push = default(ComplexFloat);
                foreach (var other in centers)
                    if (center.Minus(other, bits) is { IsZero: false } distance)
                        push = push.Plus(ComplexFloat.ONE.DividedBy(distance, bits), bits);

                if (slope.Minus(value.Times(push, bits), bits) is { IsZero: false } divisor)
                    centers[index] = center.Minus(value.DividedBy(divisor, bits), bits);
            }
        }

        return radii;
    }

    /// <summary>
    /// Whether the numbers have enough digits, and the circles are far apart.
    /// </summary>
    /// <remarks>
    /// Circles which do not touch would do for the proof. Being four times as far apart, they also tell which roots are real when the
    /// coefficients are: where a circle reaches the real numbers, the conjugate of its root is at most three radii away from its center, and so in
    /// no other circle. It has to be the root itself.
    /// </remarks>
    private static bool AreCertain(ComplexFloat[] centers, double[] radii, int bits)
    {
        for (var index = 0; index < centers.Length; index++)
        {
            if (centers[index].WithCertainParts(radii[index]) is null)
                return false;

            for (var other = 0; other < index; other++)
                if (!(centers[index].Minus(centers[other], bits).Size > ComplexFloat.SumOfSizes(radii[index], radii[other]) + ComplexFloat.SIZE_OF_FOUR))
                    return false;
        }

        return true;
    }

    /// <summary>
    /// Puts the roots into their order: the smaller real part first, and of two conjugates the one with the negative imaginary part.
    /// </summary>
    private static RootCircles Sorted(RootCircles circles)
    {
        // The real parts of two conjugates may differ by their rounding, so only the digits count which anybody gets to see:
        var context = PrecisionContexts.Of(ResultDecimals.DIGITS);
        int[] order =
        [
            ..circles.Centers
                .Select((center, index) => KeyValuePair.Create(index, center.WithCertainParts(circles.Radii[index])!.Value.ToNumber(2 * ResultDecimals.DIGITS)))
                .OrderBy(pair => pair.Value.RealPart.EDecimal.RoundToPrecision(context))
                .ThenBy(pair => pair.Value.ImaginaryPart.EDecimal)
                .Select(pair => pair.Key)
        ];

        return circles with { Centers = [..order.Select(index => circles.Centers[index])], Radii = [..order.Select(index => circles.Radii[index])] };
    }
}