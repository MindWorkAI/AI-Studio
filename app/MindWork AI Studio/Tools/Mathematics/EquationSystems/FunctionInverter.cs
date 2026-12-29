using System.Numerics;

using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// Takes the inverse of a function in an equation, from the outside to the inside: sin(1/x) = 0 becomes 1/x = 2 * pi * n and 1/x = pi + 2 * pi * n.
/// </summary>
/// <remarks>
/// AngouriMath solves such equations at once, but not reliably: for sin(1/x) = 0, it loses the first family without a word, since that has
/// no solution for n = 0, and for sin(x/2) = cos(x), it gives numbers which solve nothing. Equations such as sin(3*x) + cos(5*x) = 1 take it 10
/// seconds or more. So it only gets what is left when a single variable stands for the part with the unknowns, and only when the angles are few and
/// small multiples of that variable, see AngouriMathBehaviorTests.<br/><br/>
/// Call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="arithmetic">The arithmetic of the call.</param>
/// <param name="placeholder">The variable which stands for the part with the unknowns. The system must not use it.</param>
/// <param name="isUnknown">Whether the value of a variable is not known yet.</param>
public sealed class FunctionInverter(ExactArithmetic arithmetic, Entity.Variable placeholder, Func<Entity.Variable, bool> isUnknown)
{
    /// <summary>
    /// The highest multiple of the angle which the products in an equation reach together, such as 2 for sin(x) * cos(x) and for sin(2*x) + cos(x).
    /// </summary>
    /// <remarks>
    /// AngouriMath looks for the roots of a polynomial of twice this degree. With 2, that takes it at most 0.1 seconds; with 3, up to 2 seconds.
    /// </remarks>
    private const int MAX_ANGLE_MULTIPLE = 2;

    /// <summary>
    /// The largest number whose angle is looked for, by ExpressionSize. The numbers with a short angle are smaller.
    /// </summary>
    private const int MAX_ANGLE_SIZE = 100;

    /// <summary>
    /// The precision which tells whether a number is negative.
    /// </summary>
    private const int DIGITS = 50;

    private static readonly Entity HALF = Entity.Number.Rational.Create(1, 2);

    private readonly int position = arithmetic.Ring.UnknownFor(placeholder).Unknowns.Single();

    private readonly Dictionary<Entity.Equalsf, Inversion?> known = [];

    /// <summary>
    /// Takes the inverse of the function in an equation.
    /// </summary>
    /// <param name="equation">The equation.</param>
    /// <returns>The values of the part with the unknowns, or null when AngouriMath does not solve the equation, or not reliably.</returns>
    /// <exception cref="MathComputationException">The equation divides by 0, or takes too much work.</exception>
    public Inversion? Invert(Entity.Equalsf equation)
    {
        if (!this.known.TryGetValue(equation, out var inversion))
            this.known[equation] = inversion = this.Find(equation);

        return inversion;
    }

    private Inversion? Find(Entity.Equalsf equation)
    {
        if (ExpressionSize.Of(equation) > MathLimits.MAX_SYSTEM_FUNCTION_SIZE || this.InnerOf(equation) is not { } inner)
            return null;

        var replaced = new Entity.Equalsf(this.Replace(equation.Left, inner), this.Replace(equation.Right, inner));
        if (this.OnlyCandidateOf(replaced) is { } candidate)
            return new(inner, [new(candidate, [])], []);

        if (!this.HasPolynomialExponents(replaced))
            return null;

        ExactPolynomial? leading = null;
        var hasFraction = replaced.Nodes.OfType<Entity.Divf>().Any(fraction => this.HasPlaceholder(fraction.Divisor));
        var hasAngles = replaced.Nodes.Any(node => node is Entity.TrigonometricFunction && this.HasPlaceholder(node));
        if (hasAngles)
        {
            if (this.AnglesOf(replaced) is not { } angles || this.ScaleOf(angles, this.DifferenceOf(replaced)) is not { } scale)
                return null;

            if (scale is not { Numerator.IsOne: true, Denominator.IsOne: true })
            {
                // With whole multiples of an angle, such as sin(t) and cos(2*t) for sin(x/2) and cos(x), AngouriMath loses nothing:
                var multiple = arithmetic.Writer.Write(scale);
                replaced = new(this.Scale(replaced.Left, multiple), this.Scale(replaced.Right, multiple));
                inner /= multiple;
            }

            // AngouriMath solves 3 * tan(t) + 3 * cotan(t) - 1 = 0 at once, but not tan(t) = (1 - 3 * cotan(t)) / 3:
            hasFraction |= angles.Count > 1 && replaced.Nodes.OfType<Entity.Divf>().Any(fraction => fraction.Dividend.Nodes.Any(node => node is Entity.TrigonometricFunction && this.HasPlaceholder(node)));

            // 2 * sin(a) * cos(t) = 1 is easier to solve than sin(a + t) + sin(a - t) = 1:
            var expanded = this.DifferenceOf(new(this.WithoutShifts(replaced.Left), this.WithoutShifts(replaced.Right)));
            if (angles.Count > 1 && expanded.Unknowns.Where(this.HasPlaceholder).ToList() is [var function])
            {
                replaced = new(arithmetic.Writer.Write(expanded), Entity.Number.Integer.Zero);
                leading = expanded.CoefficientsOf(function)[^1];
            }
        }

        // AngouriMath finds more without fractions, such as the solutions of t * e^t - 1 = 0 instead of e^t = 1/t:
        var solvable = hasFraction || this.IsTooLarge(replaced) ? new(arithmetic.Writer.Write(this.DifferenceOf(replaced)), Entity.Number.Integer.Zero) : replaced;
        if (this.IsTooLarge(solvable) || this.Solve(solvable) is not { } members || members.Any(member => ExpressionSize.Of(member.Value) > MathLimits.MAX_SYSTEM_FUNCTION_SIZE))
            return null;

        var nonZeroValues = this.NewDivisorsOf(replaced, members);
        if (leading is not null && arithmetic.DependsOnVariables(leading))
            nonZeroValues = [..nonZeroValues.Append(leading).Distinct()];

        if (!hasAngles)
            return new(inner, members, nonZeroValues);

        // For sin(t) = 1, it gives the same solution twice, as pi/2 and as pi - pi/2:
        return new(inner, [..members.Select(member => member with { Value = this.WithAngles(member.Value) }).DistinctBy(member => member.Value is Entity.Providedf ? member.Value : this.Write(member.Value))], nonZeroValues);
    }

    /// <summary>
    /// The only number which may solve an equation such as arcsin(t) = 1/2: since sin(arcsin(t)) is t for every t, this is sin(1/2).
    /// </summary>
    /// <remarks>
    /// Whether it does depends on the values arcsin takes: sin(2) does not solve arcsin(t) = 2, and sin(a) solves arcsin(t) = a only on this condition.
    /// </remarks>
    /// <returns>The number, or null for another equation.</returns>
    private Entity? OnlyCandidateOf(Entity.Equalsf equation)
    {
        var (function, value) = this.HasPlaceholder(equation.Left) ? (equation.Left, equation.Right) : (equation.Right, equation.Left);
        if (this.HasPlaceholder(value) || !function.DirectChildren.SequenceEqual([placeholder]))
            return null;

        Entity? candidate = function switch
        {
            Entity.Arcsinf => MathS.Sin(value),
            Entity.Arccosf => MathS.Cos(value),
            Entity.Arctanf => MathS.Tan(value),
            Entity.Arccotanf => MathS.Cotan(value),
            _ => null,
        };

        return candidate is not null && MathVariables.HasAny(value) ? new Entity.Providedf(candidate, new Entity.Equalsf(function.Substitute(placeholder, candidate), value)) : candidate;
    }

    private bool IsTooLarge(Entity.Equalsf equation) => equation.Left.Nodes.Concat(equation.Right.Nodes).Count(this.HasPlaceholder) > MathLimits.MAX_SYSTEM_UNKNOWN_SIZE;

    private IReadOnlyList<SolutionMember>? Solve(Entity.Equalsf equation)
    {
        var solutions = equation.Solve(placeholder);
        return MathSolutions.HasUnsolvedPart(solutions) ? null : MathSolutions.MembersOf(solutions);
    }

    /// <summary>
    /// The largest part of an equation which has all of its unknowns, wherever they occur, but is no side of its own already.
    /// </summary>
    private Entity? InnerOf(Entity.Equalsf equation)
    {
        var (hasLeft, hasRight) = (this.HasUnknown(equation.Left), this.HasUnknown(equation.Right));
        return equation.Left.Nodes.Concat(equation.Right.Nodes)
            .Where(this.HasUnknown)
            .Distinct()
            .Where(node => (hasRight || !node.Equals(equation.Left)) && (hasLeft || !node.Equals(equation.Right)))
            .OrderByDescending(node => node.Nodes.Count())
            .FirstOrDefault(node => !this.HasUnknown(this.Replace(equation.Left, node)) && !this.HasUnknown(this.Replace(equation.Right, node)));
    }

    /// <summary>
    /// Whether the placeholder occurs in no exponent such as 1/t, whose inverse has no value for some members of a family.
    /// </summary>
    private bool HasPolynomialExponents(Entity equation) => equation.Nodes.OfType<Entity.Powf>().Select(power => power.Exponent).Where(this.HasPlaceholder).All(exponent =>
    {
        var value = arithmetic.Reader.Read(exponent);
        return !value.Denominator.Unknowns.Any(this.HasPlaceholder) && value.Numerator.Unknowns.Where(this.HasPlaceholder).All(unknown => unknown == this.position);
    });

    /// <summary>
    /// The angles of an equation.
    /// </summary>
    /// <returns>The angles, or null when the placeholder occurs anywhere else, such as in sqrt(1 - sin(t)^2) or sin(t) + t.</returns>
    private IReadOnlyList<AngleUnknown>? AnglesOf(Entity.Equalsf equation)
    {
        var angles = new List<AngleUnknown>();
        foreach (var unknown in this.DifferenceOf(equation).Unknowns.Where(this.HasPlaceholder))
        {
            var function = arithmetic.Ring.Unknowns[unknown].Expression;
            if (function is not (Entity.Sinf or Entity.Cosf or Entity.Tanf or Entity.Cotanf))
                return null;

            var angle = arithmetic.Reader.Read(function.DirectChildren[0]);
            if (angle.Numerator.CoefficientsOf(this.position) is not [_, var factor] || angle.Numerator.Unknowns.Concat(angle.Denominator.Unknowns).Count(this.HasPlaceholder) != 1)
                return null;

            angles.Add(new(unknown, function, arithmetic.Cancellation.Cancel(arithmetic.Fractions.Of(factor, angle.Denominator))));
        }

        return angles;
    }

    /// <summary>
    /// What the placeholder has to be multiplied by to make all angles the smallest whole multiples of it.
    /// </summary>
    /// <returns>The scale, or null when there is none, or when the multiples are too large.</returns>
    private ExactFraction? ScaleOf(IReadOnlyList<AngleUnknown> angles, ExactPolynomial difference)
    {
        if (angles.Count == 0)
            return null;

        var ratios = new List<BigInteger[]>();
        foreach (var angle in angles)
        {
            if (arithmetic.Cancellation.Cancel(arithmetic.Fractions.Divide(angle.Factor, angles[0].Factor)) is not { Numerator.Integer: { } numerator, Denominator.Integer: { } denominator })
                return null;

            ratios.Add([numerator, denominator]);
        }

        var commonDenominator = ratios.Aggregate(BigInteger.One, (all, ratio) => all / BigInteger.GreatestCommonDivisor(all, ratio[1]) * ratio[1]);
        BigInteger[] multiples = [..ratios.Select(ratio => ratio[0] * commonDenominator / ratio[1])];
        var divisor = multiples.Aggregate(BigInteger.Zero, BigInteger.GreatestCommonDivisor);
        var sizes = angles.Zip(multiples).ToDictionary(pair => pair.First, pair => BigInteger.Abs(pair.Second / divisor));

        // A single function needs no polynomial, however large its power:
        if (angles.Count > 1)
        {
            var products = difference.Terms.Keys.Max(term => angles.Where(angle => !angle.IsQuotient).Aggregate(BigInteger.Zero, (sum, angle) => sum + term.Monomial.ExponentOf(angle.Position) * sizes[angle]));
            var quotients = angles.Where(angle => angle.IsQuotient).Aggregate(BigInteger.Zero, (sum, angle) => sum + difference.Terms.Keys.Max(term => term.Monomial.ExponentOf(angle.Position)) * sizes[angle]);
            if (products + quotients > MAX_ANGLE_MULTIPLE)
                return null;
        }

        // The sign is free, and y = 2 * pi * n looks better than y = -2 * pi * n:
        var scale = arithmetic.Cancellation.Cancel(arithmetic.Fractions.Divide(ExactFraction.Of(multiples[0] / divisor), angles[0].Factor));
        return ExactWriter.IsNegativeThroughout(scale.Numerator) ? scale with { Numerator = scale.Numerator.Negated() } : scale;
    }

    /// <summary>
    /// Multiplies the placeholder by a scale in the angles of one side.
    /// </summary>
    private Entity Scale(Entity side, Entity scale)
    {
        return side.Replace(node => node switch
        {
            Entity.Sinf(var angle) => new Entity.Sinf(Multiply(angle)),
            Entity.Cosf(var angle) => new Entity.Cosf(Multiply(angle)),
            Entity.Tanf(var angle) => new Entity.Tanf(Multiply(angle)),
            Entity.Cotanf(var angle) => new Entity.Cotanf(Multiply(angle)),
            _ => node,
        });

        Entity Multiply(Entity angle) => this.HasPlaceholder(angle) ? this.Write(angle.Substitute(placeholder, scale * placeholder)) : angle;
    }

    /// <summary>
    /// Writes the sines and cosines of one side with the angle of the placeholder alone, such as sin(a) * cos(t) + cos(a) * sin(t) for sin(a + t).
    /// </summary>
    private Entity WithoutShifts(Entity side) => side.Replace(node =>
    {
        if (node is not (Entity.Sinf or Entity.Cosf) || !this.HasPlaceholder(node))
            return node;

        var angle = arithmetic.Reader.Read(node.DirectChildren[0]);
        if (angle.Numerator.CoefficientsOf(this.position) is not [var constant, var factor])
            return node;

        // The angle of sin(a - t) is -t, so its sine is -sin(t):
        var isNegative = ExactWriter.IsNegativeThroughout(factor);
        var shift = arithmetic.Writer.Write(arithmetic.Fractions.Of(constant, angle.Denominator));
        var multiple = arithmetic.Writer.Write(arithmetic.Fractions.Of(isNegative ? factor.Negated() : factor, angle.Denominator)) * placeholder;
        var sine = isNegative ? -MathS.Sin(multiple) : MathS.Sin(multiple);
        return node is Entity.Sinf
            ? MathS.Sin(shift) * MathS.Cos(multiple) + MathS.Cos(shift) * sine
            : MathS.Cos(shift) * MathS.Cos(multiple) - MathS.Sin(shift) * sine;
    });

    /// <summary>
    /// The divisors which the values have, but the equation does not have, as far as they depend on variables.
    /// </summary>
    /// <remarks>
    /// AngouriMath does not say that its solutions of cos(a + t) + cos(a - t) = 0 hold only where cos(a) is not 0. Inside a logarithm, the divisor is
    /// easy to overlook.
    /// </remarks>
    private IReadOnlyList<ExactPolynomial> NewDivisorsOf(Entity equation, IReadOnlyList<SolutionMember> members)
    {
        HashSet<Entity> divisors = [..equation.Nodes.OfType<Entity.Divf>().Select(fraction => fraction.Divisor)];
        return [..members.SelectMany(member => member.Value.Nodes.OfType<Entity.Divf>().Select(fraction => fraction.Divisor))
            .Distinct()
            .Where(divisor => !divisors.Contains(divisor) && MathVariables.HasAny(divisor))
            .Select(divisor => arithmetic.Reader.Read(divisor).Numerator)
            .Where(divisor => arithmetic.DependsOnVariables(divisor) && !this.IsNeverZero(divisor))
            .Select(divisor => arithmetic.Reader.Read(this.WithCosines(arithmetic.Writer.Write(divisor))).Numerator)
            .Distinct()];
    }

    /// <summary>
    /// Whether a value is a product of powers such as e^a and values such as lambertw(n, 2), which are never 0.
    /// </summary>
    /// <param name="value">The value, which is not 0 itself.</param>
    /// <returns>True, when it is.</returns>
    public bool IsNeverZero(ExactPolynomial value) => value.Terms.Count == 1 && value.Unknowns.All(unknown => arithmetic.Ring.Unknowns[unknown].Expression is Entity.Powf(Entity.Constant or Entity.Number.Rational { IsPositive: true }, _) or Entity.LambertWf(_, Entity.Number.Rational { IsZero: false }));

    /// <summary>
    /// Writes e^(i * a) as cos(a) + i * sin(a), since AngouriMath solves an equation with angles for a power of e.
    /// </summary>
    private Entity WithCosines(Entity expression) => expression.Replace(node =>
    {
        if (node is not Entity.Powf(Entity.Constant { Name: "e" }, var exponent))
            return node;

        var value = arithmetic.Cancellation.Cancel(arithmetic.Reader.Read(exponent / MathS.i));
        var isNegative = ExactWriter.IsNegativeThroughout(value.Numerator);
        var angle = arithmetic.Writer.Write(isNegative ? value with { Numerator = value.Numerator.Negated() } : value);
        if (angle.Nodes.Any(part => part is Entity.Number.Complex and not Entity.Number.Real))
            return node;

        var sine = MathS.i * MathS.Sin(angle);
        return (isNegative ? MathS.Cos(angle) - sine : MathS.Cos(angle) + sine).InnerSimplified;
    });

    /// <summary>
    /// Writes ln(3/5 + 4/5 * i) / i as arccos(3/5). Both are the angle of this number, but only one of them looks real.
    /// </summary>
    private Entity WithAngles(Entity value) => value.Replace(node =>
    {
        if (node is not Entity.Divf(Entity.Logf(Entity.Constant { Name: "e" }, var number), var divisor) || !divisor.Equals(MathS.i) || ExpressionSize.Of(number) > MAX_ANGLE_SIZE)
            return node;

        // The square root of -cos(a) / cos(a) is i for every a:
        number = this.WithCosines(number);
        return this.AngleOf(MathVariables.HasAny(number) ? this.Write(number) : number) ?? node;
    });

    /// <summary>
    /// The angle of a number whose absolute value is 1, more than -pi and up to pi, as the logarithm gives it.
    /// </summary>
    private Entity? AngleOf(Entity number)
    {
        if (MathVariables.HasAny(number))
            return null;

        switch (number)
        {
            case Entity.Powf(var radicand, Entity.Number.Rational exponent) when exponent.Equals(HALF):
                return this.AngleOf(radicand) is { } whole ? whole / 2 : null;

            case Entity.Mulf(Entity.Number.Integer factor, var opposite) when factor.EInteger.Equals(EInteger.FromInt32(-1)):
                return this.AngleOf(opposite) is { } half ? SignOf(half) > 0 ? half - MathS.pi : half + MathS.pi : null;
        }

        // Only for such a number, half the sum of it and its inverse is its real part:
        var value = arithmetic.Reader.Read(number);
        var inverse = arithmetic.Fractions.Divide(ExactFraction.ONE, value);
        var real = arithmetic.Cancellation.Cancel(arithmetic.Fractions.Divide(arithmetic.Fractions.Add(value, inverse), ExactFraction.Of(new BigInteger(2))));
        var imaginary = arithmetic.Cancellation.Cancel(arithmetic.Fractions.Divide(arithmetic.Fractions.Subtract(value, inverse), arithmetic.Reader.Read(2 * MathS.i)));
        if (!IsReal(real) || !IsReal(imaginary))
            return null;

        var angle = MathS.Arccos(arithmetic.Writer.Write(real));
        return SignOf(arithmetic.Writer.Write(imaginary)) < 0 ? -angle : angle;

        bool IsReal(ExactFraction part) => !part.HasUnknowns && ((part.Numerator.Roots | part.Denominator.Roots) & ExactTerm.IMAGINARY_UNIT) == 0;
    }

    private static int SignOf(Entity number) => NumericEvaluator.EvaluateAt(number, DIGITS).RealPart.EDecimal.Sign;

    private Entity Write(Entity expression) => arithmetic.Writer.Write(arithmetic.Cancellation.Cancel(arithmetic.Reader.Read(expression)));

    private ExactPolynomial DifferenceOf(Entity.Equalsf equation) => arithmetic.Fractions.Subtract(arithmetic.Reader.Read(equation.Left), arithmetic.Reader.Read(equation.Right)).Numerator;

    private Entity Replace(Entity side, Entity part) => side.Replace(node => node.Equals(part) ? placeholder : node);

    private bool HasPlaceholder(int unknown) => this.HasPlaceholder(arithmetic.Ring.Unknowns[unknown].Expression);

    private bool HasPlaceholder(Entity expression) => expression.ContainsNode(placeholder);

    private bool HasUnknown(Entity expression) => MathVariables.FreeIn(expression).Any(isUnknown);
}