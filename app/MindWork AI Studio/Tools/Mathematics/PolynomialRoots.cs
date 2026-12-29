using System.Numerics;

using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Finds the roots of a polynomial of one unknown, such as the eigenvalues of a matrix.
/// </summary>
/// <remarks>
/// Up to the second degree, a root is written out, such as (5 + sqrt(33)) / 2. Beyond that, its formula takes hundreds of characters, or
/// there is none, so the polynomial itself says it best. Where there is a formula, it still leads to the decimals of the roots.<br/><br/>
/// Make one for each call of a tool, and call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="arithmetic">The arithmetic the polynomials belong to.</param>
/// <param name="unknown">The position of the unknown in the ring.</param>
/// <param name="logger">Hears about formulas whose values are no roots.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class PolynomialRoots(ExactArithmetic arithmetic, int unknown, ILogger logger, CancellationToken token)
{
    /// <summary>
    /// The precision at which formulas are evaluated, and at which roots are put into their order.
    /// </summary>
    private const int PRECISION = 60;

    /// <summary>
    /// The highest degree for which every polynomial has formulas for its roots.
    /// </summary>
    private const int MAX_DEGREE_OF_FORMULAS = 4;

    /// <summary>
    /// The digits of the coefficients in a formula, since it only says where to look for a root.
    /// </summary>
    /// <remarks>
    /// On a Mac, the formulas for a polynomial of the fourth degree take 60 milliseconds with 20 digits, but 3 seconds with 300. With
    /// roots or constants among the coefficients, they would lose their digits as well.
    /// </remarks>
    private const int DIGITS_OF_FORMULAS = 20;

    /// <summary>
    /// Writes out the roots of a polynomial of the first or second degree.
    /// </summary>
    /// <param name="polynomial">The polynomial, whose roots are different.</param>
    /// <returns>One or two roots, or null for any other degree.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public IReadOnlyList<ExactFraction>? ValuesOf(ExactPolynomial polynomial)
    {
        var fractions = arithmetic.Fractions;
        switch (polynomial.CoefficientsOf(unknown))
        {
            case [var constant, var slope]:
                return [arithmetic.Cancellation.Cancel(fractions.Divide(ExactFraction.Of(constant.Negated()), ExactFraction.Of(slope)))];

            case [var constant, var middle, var first]:
                var discriminant = arithmetic.Ring.DifferenceOfProducts(middle, middle, ExactPolynomial.Of(4), arithmetic.Ring.Multiply(first, constant));
                var root = this.SquareRootOf(discriminant);
                var divisor = ExactFraction.Of(arithmetic.Ring.Multiply(ExactPolynomial.Of(2), first));
                var center = ExactFraction.Of(middle.Negated());
                return
                [
                    arithmetic.Cancellation.Cancel(fractions.Divide(fractions.Subtract(center, root), divisor)),
                    arithmetic.Cancellation.Cancel(fractions.Divide(fractions.Add(center, root), divisor)),
                ];

            default:
                return null;
        }
    }

    /// <summary>
    /// Finds the decimals of all roots of a polynomial which has formulas for them. The formulas are far too long to be shown.
    /// </summary>
    /// <remarks>
    /// There are formulas up to the fourth degree. They also serve x^8 - x^4 - 1, which is of the second degree in x^4. Any other
    /// polynomial would keep AngouriMath busy for seconds before it gives up.
    /// </remarks>
    /// <param name="polynomial">The polynomial without variables other than its own, whose roots are different.</param>
    /// <param name="expression">The same polynomial as an expression.</param>
    /// <param name="variable">The variable of the polynomial.</param>
    /// <returns>As many numbers as the degree says, in their order, or null when there is no formula for one of the roots.</returns>
    public IReadOnlyList<Entity.Number.Complex>? NumbersFor(ExactPolynomial polynomial, Entity expression, Entity.Variable variable)
    {
        int[] exponents = [..polynomial.Terms.Keys.Select(term => term.Monomial.ExponentOf(unknown)).Distinct()];
        var degree = exponents.Max();
        if (degree / exponents.Aggregate((all, one) => (int)BigInteger.GreatestCommonDivisor(all, one)) > MAX_DEGREE_OF_FORMULAS)
            return null;

        if (RootRefinement.NumbersOf([..polynomial.CoefficientsOf(unknown).Select(arithmetic.Writer.Write)], token) is not { } coefficients)
            return null;

        // Where the roots lie close together, only the formulas of the whole polynomial tell them apart:
        if (polynomial.HasRoots || polynomial.Unknowns.Any(other => other != unknown) || polynomial.Digits > DIGITS_OF_FORMULAS)
        {
            var shortened = RootRefinement.Shortened(coefficients, DIGITS_OF_FORMULAS).Select(Entity (coefficient, exponent) => coefficient * variable.Pow(exponent)).Aggregate((sum, term) => sum + term);
            if (this.ApproximationsOf(shortened, variable, degree) is { } rough && RootRefinement.Refine(coefficients, rough, token) is { } found)
                return found;
        }

        if (this.ApproximationsOf(expression, variable, degree) is not { } approximations)
            return null;

        if (RootRefinement.Refine(coefficients, approximations, token) is { } numbers)
            return numbers;

        logger.LogWarning("The formulas for the roots of a polynomial of degree {Degree} do not lead to its roots, so it is taken for one without formulas.", degree);
        return null;
    }

    /// <summary>
    /// Evaluates the formulas for the roots of a polynomial.
    /// </summary>
    /// <returns>As many numbers as the degree says, or null when there is no formula for one of the roots.</returns>
    private IReadOnlyList<Entity.Number.Complex>? ApproximationsOf(Entity polynomial, Entity.Variable variable, int degree)
    {
        token.ThrowIfCancellationRequested();
        var solutions = MathS.Equality(polynomial, Entity.Number.Integer.Zero).Solve(variable);
        if (MathSolutions.HasUnsolvedPart(solutions) || MathSolutions.MembersOf(solutions) is not { } members || members.Count != degree || members.Any(member => member.Indices.Count > 0 || MathVariables.HasAny(member.Value)))
            return null;

        return [..members.Select(member => NumericEvaluator.EvaluateAt(member.Value, PRECISION))];
    }

    /// <summary>
    /// Puts numbers into their order: the smaller real part first, and of two conjugates the one with the negative imaginary part.
    /// </summary>
    /// <typeparam name="T">What the numbers belong to.</typeparam>
    /// <param name="items">The items.</param>
    /// <param name="numberOf">The number of an item, an expression without variables.</param>
    /// <returns>The items in their order.</returns>
    public static IReadOnlyList<T> Sort<T>(IEnumerable<T> items, Func<T, Entity> numberOf)
    {
        // The real parts of two conjugates may differ by their rounding:
        var context = EContext.ForPrecision(PRECISION / 2);
        return [..items
            .Select(item => KeyValuePair.Create(item, NumericEvaluator.EvaluateAt(numberOf(item), PRECISION)))
            .OrderBy(pair => pair.Value.RealPart.EDecimal.RoundToPrecision(context))
            .ThenBy(pair => pair.Value.ImaginaryPart.EDecimal)
            .Select(pair => pair.Key)];
    }

    /// <summary>
    /// A square root of a value, exactly where it is the square of a polynomial, and otherwise as an unknown.
    /// </summary>
    /// <remarks>
    /// Which of the two square roots it is stays open, since a polynomial has both of them among its roots.
    /// </remarks>
    private ExactFraction SquareRootOf(ExactPolynomial value)
    {
        if (this.RootOfComplexInteger(value) is { } complexRoot)
            return complexRoot;

        var content = value.LeadingCoefficient.Sign < 0 ? -value.Content : value.Content;
        if (this.RootOfSquare(value.WithoutFactor(content, ExactMonomial.ONE)) is not { } root)
            return this.RootWithoutSquares(value);

        return arithmetic.Fractions.Multiply(arithmetic.Reader.Read(MathS.Sqrt(arithmetic.Writer.Write(ExactPolynomial.Of(content)))), ExactFraction.Of(root));
    }

    /// <summary>
    /// A square root with every known square in front of it, such as 2 * r * sqrt(m + 1) for 4 * r^2 * m + 4 * r^2.
    /// </summary>
    private ExactFraction RootWithoutSquares(ExactPolynomial value)
    {
        var ring = arithmetic.Ring;
        var number = ring.SquareRootOf(value.Content)?.LeadingCoefficient ?? BigInteger.One;
        var outside = ExactPolynomial.Of(number);
        var inside = value.WithoutFactor(number * number, ExactMonomial.ONE);
        foreach (var (factor, exponent) in arithmetic.Cancellation.FactorsOf(inside).Factors.Where(factor => factor.Value > 1))
        {
            var root = Enumerable.Repeat(factor, exponent / 2).Aggregate(ExactPolynomial.ONE, ring.Multiply);
            outside = ring.Multiply(outside, root);
            inside = new ExactDivisor(ring, ring.Multiply(root, root)).Divide(inside) ?? throw new InvalidOperationException("A factor does not divide its product.");
        }

        return arithmetic.Fractions.Multiply(arithmetic.Reader.Read(MathS.Sqrt(arithmetic.Writer.Write(inside))), ExactFraction.Of(outside));
    }

    /// <summary>
    /// The square root of a + b*i for two integers, such as 2 - 2*i for -8*i, or null when it takes a root inside of a root.
    /// </summary>
    /// <remarks>
    /// With r for the absolute value, the real part is sqrt((r + a) / 2), and the imaginary part sqrt((r - a) / 2) with the sign of b.
    /// </remarks>
    private ExactFraction? RootOfComplexInteger(ExactPolynomial value)
    {
        var imaginaryUnit = new ExactTerm(ExactTerm.IMAGINARY_UNIT, ExactMonomial.ONE);
        if (!value.Terms.TryGetValue(imaginaryUnit, out var imaginary) || value.Terms.Keys.Any(term => term != ExactTerm.ONE && term != imaginaryUnit))
            return null;

        var ring = arithmetic.Ring;
        var real = value.Terms.GetValueOrDefault(ExactTerm.ONE);
        if (ring.SquareRootOf(real * real + imaginary * imaginary) is not { Integer: { } size } || ring.SquareRootOf(2 * (size + real)) is not { } realPart || ring.SquareRootOf(2 * (size - real)) is not { } imaginaryPart)
            return null;

        var root = ring.Add(realPart, ring.Multiply(ExactPolynomial.Of(imaginaryUnit, imaginary.Sign), imaginaryPart));
        return arithmetic.Fractions.Divide(ExactFraction.Of(root), ExactFraction.Of(2));
    }

    /// <summary>
    /// The polynomial whose square a polynomial without roots is, or null when it is no square.
    /// </summary>
    /// <remarks>
    /// The largest term of the square is the square of the largest term. Each further term follows from the largest one of what is left.
    /// </remarks>
    private ExactPolynomial? RootOfSquare(ExactPolynomial square)
    {
        if (square.HasRoots || HalfOf(square.LeadingMonomial) is not { } first || arithmetic.Ring.SquareRootOf(square.LeadingCoefficient) is not { Integer: { } coefficient })
            return null;

        var root = ExactPolynomial.Of(new(0, first), coefficient);
        for (var count = 0; count < square.Terms.Count; count++)
        {
            var rest = arithmetic.Ring.Add(square, arithmetic.Ring.Multiply(root, root).Negated());
            if (rest.IsZero)
                return root;

            var next = BigInteger.DivRem(rest.LeadingCoefficient, 2 * coefficient, out var remainder);
            if (!remainder.IsZero || rest.LeadingMonomial.DividedBy(first) is not { } monomial || monomial.CompareTo(first) >= 0)
                return null;

            root = arithmetic.Ring.Add(root, ExactPolynomial.Of(new(0, monomial), next));
        }

        return null;
    }

    private static ExactMonomial? HalfOf(ExactMonomial monomial) => monomial.Unknowns.Any(unknown => monomial.ExponentOf(unknown) % 2 == 1)
        ? null
        : monomial.Unknowns.Aggregate(ExactMonomial.ONE, (product, unknown) => product.Times(ExactMonomial.PowerOf(unknown, monomial.ExponentOf(unknown) / 2)));
}