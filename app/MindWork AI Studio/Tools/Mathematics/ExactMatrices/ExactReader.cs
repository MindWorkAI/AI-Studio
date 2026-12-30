using System.Globalization;
using System.Numerics;

using AIStudio.Chat;

using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Turns the entries of a matrix into fractions of an ExactRing.
/// </summary>
/// <remarks>
/// It takes an expression apart as far as arithmetic and square roots reach. Whatever is left becomes an unknown: a variable, pi,
/// sin(1), 2^(1/3), or sin(t).<br/><br/>
/// Before that, a number such as cos(pi/3) becomes the one AngouriMath knows for it, 1/2, since rotations and Fourier matrices are
/// full of them. AngouriMath also takes sin(1/10^20) for 0, so such a value counts only when many digits confirm it.
/// AngouriMath leaves e^(i*pi/4) as it is; here, it becomes the cosine and i times the sine of the angle first.<br/><br/>
/// The entries come from EntryReader. Make one reader for each call of a tool, and call it inside a computation of
/// MathComputationService.
/// </remarks>
/// <param name="ring">The ring which gets the unknowns.</param>
/// <param name="fractions">Computes with the fractions of the ring.</param>
/// <param name="writer">Writes the number below a root, so that the same one always becomes the same unknown.</param>
/// <param name="zeroTest">Decides whether a divisor is 0.</param>
/// <param name="doubtfulValues">Counts the values which take many digits.</param>
public sealed class ExactReader(ExactRing ring, ExactFractions fractions, ExactWriter writer, ExactZeroTest zeroTest, DoubtfulValues doubtfulValues)
{
    private const int MAX_SHOWN_LENGTH = 120;

    /// <summary>
    /// The largest denominator of a multiple of pi for which a few dozen digits confirm a cosine.
    /// </summary>
    private const int MAX_DENOMINATOR_OF_ANGLE = 120;

    private static readonly BigInteger TWO = new(2);

    private readonly Dictionary<Entity, ExactFraction> known = [];

    private readonly List<ExactPolynomial> divisors = [];

    /// <summary>
    /// Whether the expression being read is what AngouriMath made of a number already.
    /// </summary>
    private bool isSimplified;

    /// <summary>
    /// The different divisors with variables, in the order in which they came up. The entries have no value where one of them is 0.
    /// </summary>
    public IReadOnlyList<ExactPolynomial> Divisors => this.divisors;

    /// <summary>
    /// Whether every entry so far is certain to be what it was read as. Taking 2 for e^(ln(2)) rests on digits.
    /// </summary>
    public bool IsCertain { get; private set; } = true;

    /// <summary>
    /// Reads an entry.
    /// </summary>
    /// <param name="expression">The entry.</param>
    /// <returns>The entry as a fraction.</returns>
    /// <exception cref="MathComputationException">The entry divides by 0, has too large a power, or takes too much work.</exception>
    public ExactFraction Read(Entity expression)
    {
        if (this.known.TryGetValue(expression, out var value))
            return value;

        return this.known[expression] = this.ReadNew(expression);
    }

    private ExactFraction ReadNew(Entity expression) => expression switch
    {
        Entity.Number.Rational rational => this.FractionOf(rational),
        Entity.Number.Complex { RealPart: Entity.Number.Rational real, ImaginaryPart: Entity.Number.Rational imaginary } => fractions.Add(this.FractionOf(real), fractions.Multiply(this.FractionOf(imaginary), this.RootOfInteger(BigInteger.MinusOne)!)),

        Entity.Sumf(var first, var second) => fractions.Add(this.Read(first), this.Read(second)),
        Entity.Minusf(var minuend, var subtrahend) => fractions.Subtract(this.Read(minuend), this.Read(subtrahend)),
        Entity.Mulf(var first, var second) => fractions.Multiply(this.Read(first), this.Read(second)),
        Entity.Divf(var dividend, var divisor) => fractions.Divide(this.Read(dividend), this.AsDivisor(this.Read(divisor), expression)),
        Entity.Powf(var powerBase, var exponent) when this.RationalValueOf(exponent) is { } value => this.PowerOf(powerBase, value, expression),

        Entity.Variable => this.UnknownFor(expression),
        _ when MathVariables.HasAny(expression) => this.UnknownFor(expression),
        _ => this.ReadNumber(expression),
    };

    private ExactFraction FractionOf(Entity.Number.Rational value) => fractions.Of(ExactPolynomial.Of(value.ERational.Numerator.ToBigInteger()), ExactPolynomial.Of(value.ERational.Denominator.ToBigInteger()));

    private ExactFraction UnknownFor(Entity expression) => ExactFraction.Of(ring.UnknownFor(expression));

    private ExactFraction? RootOfInteger(BigInteger radicand) => ring.SquareRootOf(radicand) is { } root ? ExactFraction.Of(root) : null;

    /// <summary>
    /// Makes sure that a divisor is not 0, and remembers it when it may become 0 for some values of its variables.
    /// </summary>
    private ExactFraction AsDivisor(ExactFraction value, Entity quotient)
    {
        if (zeroTest.IsZero(value.Numerator))
            throw new MathComputationException($"'{Show(quotient)}' divides by 0.");

        if (value.Numerator.Unknowns.Any(unknown => ring.Unknowns[unknown].Kind is ExactUnknownKind.VARIABLE or ExactUnknownKind.FUNCTION))
        {
            var divisor = value.Numerator.WithoutFactor(value.Numerator.LeadingCoefficient.Sign < 0 ? -value.Numerator.Content : value.Numerator.Content, ExactMonomial.ONE);
            if (!this.divisors.Contains(divisor))
                this.divisors.Add(divisor);
        }

        return value;
    }

    /// <summary>
    /// The exponent of a power when it is rational. The exponent of 2^(3/2) is a division, not a fraction.
    /// </summary>
    private ExactFraction? RationalValueOf(Entity exponent) => !MathVariables.HasAny(exponent) && this.Read(exponent) is { Numerator.Integer: not null, Denominator.Integer: not null } value ? value : null;

    private ExactFraction PowerOf(Entity powerBase, ExactFraction exponent, Entity power)
    {
        var numerator = exponent.Numerator.Integer!.Value;
        var denominator = exponent.Denominator.Integer!.Value;
        if (BigInteger.Max(BigInteger.Abs(numerator), denominator) > MathLimits.MAX_MATRIX_ENTRY_EXPONENT)
            throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"'{Show(power)}' has too large an exponent: in an entry of a matrix, it is a fraction of integers up to {MathLimits.MAX_MATRIX_ENTRY_EXPONENT:N0}."));

        var value = denominator.IsOne ? this.Read(powerBase) : this.RootOf(this.Read(powerBase), (int)denominator);
        if (numerator.IsZero && zeroTest.IsZero(value.Numerator))
            throw new MathComputationException($"'{Show(power)}' has no value, since 0^0 has none.");

        // A power whose exponent is 0 is 1, but it needs a base other than 0 as well:
        if (numerator.Sign <= 0)
            this.AsDivisor(value, power);

        // Each coefficient of the power stays below the power of the sum of all coefficients:
        var digits = DigitsOf(value.Numerator) + DigitsOf(value.Denominator);
        if (digits * (double)BigInteger.Abs(numerator) > MathLimits.MAX_EXACT_DIGITS)
            throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"'{Show(power)}' would have more than {MathLimits.MAX_EXACT_DIGITS:N0} digits as an exact number, which is the limit of the tool."));

        return fractions.Power(value, (int)numerator);
    }

    private static double DigitsOf(ExactPolynomial value) => value.IsZero ? 0 : BigInteger.Log10(value.Terms.Values.Aggregate(BigInteger.Zero, (sum, coefficient) => sum + BigInteger.Abs(coefficient)));

    /// <summary>
    /// A root of a value: exactly for a rational number where possible, otherwise as an unknown.
    /// </summary>
    private ExactFraction RootOf(ExactFraction value, int degree)
    {
        if (value.IsZero)
            return value;

        if (value is { Numerator.Integer: { } numerator, Denominator.Integer: { } denominator })
        {
            // 4^(1/6) is 2^(1/3), and 8^(1/3) is 2. A negative number keeps its principal root:
            for (var divisor = degree; divisor > 1 && numerator.Sign > 0; divisor--)
                while (degree % divisor == 0 && IntegerRootOf(numerator, divisor) is { } numeratorRoot && IntegerRootOf(denominator, divisor) is { } denominatorRoot)
                {
                    numerator = numeratorRoot;
                    denominator = denominatorRoot;
                    degree /= divisor;
                }

            value = fractions.Of(ExactPolynomial.Of(numerator), ExactPolynomial.Of(denominator));
            if (degree == 1)
                return value;

            if (degree == 2 && this.RootOfInteger(numerator * denominator) is { } root)
                return fractions.Divide(root, ExactFraction.Of(denominator));

            return this.ReadNumber(PowerWithRoot(writer.Write(value), degree));
        }

        // sqrt(sqrt(2)) is 2^(1/4), so its fourth power is 2:
        if (value.Denominator.Integer is { } divisorOfRoot && value.Numerator.Terms.Count == 1)
        {
            var (term, coefficient) = value.Numerator.Terms.Single();
            if (term.Monomial.IsOne && (term.Roots & ExactTerm.IMAGINARY_UNIT) == 0 && coefficient.Sign > 0)
                return this.RootOf(fractions.Of(ExactPolynomial.Of(coefficient * coefficient * ring.RadicandOf(term.Roots)), ExactPolynomial.Of(divisorOfRoot * divisorOfRoot)), 2 * degree);
        }

        // The root of a positive factor is one of its own, so that sqrt(4*x) is 2 * sqrt(x):
        var content = fractions.Of(ExactPolynomial.Of(value.Numerator.Content), ExactPolynomial.Of(value.Denominator.Content));
        var rest = fractions.Divide(value, content);
        var written = PowerWithRoot(writer.Write(rest), degree);
        var rootOfRest = MathVariables.HasAny(written) ? this.UnknownFor(written) : this.ReadNumber(written);
        return content.Equals(ExactFraction.ONE) ? rootOfRest : fractions.Multiply(this.RootOf(content, degree), rootOfRest);
    }

    private static Entity PowerWithRoot(Entity powerBase, int degree) => MathS.Pow(powerBase, Entity.Number.Rational.Create(EInteger.One, EInteger.FromInt32(degree)));

    /// <summary>
    /// The root of a positive integer when it is an integer as well.
    /// </summary>
    private static BigInteger? IntegerRootOf(BigInteger value, int degree)
    {
        // Between these bounds, the root lies. Each step halves their distance:
        var low = BigInteger.One;
        var high = BigInteger.One << (int)(value.GetBitLength() / degree + 1);
        while (low <= high)
        {
            var middle = (low + high) / TWO;
            var comparison = BigInteger.Pow(middle, degree).CompareTo(value);
            if (comparison == 0)
                return middle;

            if (comparison < 0)
                low = middle + BigInteger.One;
            else
                high = middle - BigInteger.One;
        }

        return null;
    }

    /// <summary>
    /// Reads a number which is neither arithmetic nor a power with a rational exponent, such as cos(pi/3) or sin(1).
    /// </summary>
    private ExactFraction ReadNumber(Entity expression)
    {
        if (this.isSimplified)
            return this.UnknownFor(expression);

        if (this.ReadTurn(expression) is { } turn)
            return turn;

        var simplified = this.SimplerValueOf(expression);
        if (simplified.Equals(expression) || !this.HaveSameValue(expression, simplified))
            return this.UnknownFor(expression);

        this.isSimplified = true;
        try
        {
            return this.Read(simplified);
        }
        finally
        {
            this.isSimplified = false;
        }
    }

    /// <summary>
    /// What AngouriMath makes of a number.
    /// </summary>
    /// <remarks>
    /// It knows cos(pi/12), but neither cos(5*pi/12) nor sin(5*pi/12). The sine and the cosine of the complementary angle are
    /// the same numbers.
    /// </remarks>
    private Entity SimplerValueOf(Entity number)
    {
        var simplified = number.InnerSimplified;
        if (number is not (Entity.Sinf or Entity.Cosf or Entity.Tanf or Entity.Cotanf) || !simplified.Nodes.Any(node => node is Entity.TrigonometricFunction) || this.MultipleOf(MathS.pi, 0, number.DirectChildren[0]) is not { } multiple)
            return simplified;

        var complement = writer.Write(fractions.Subtract(fractions.Of(ExactPolynomial.ONE, ExactPolynomial.Of(TWO)), multiple)) * MathS.pi;
        var other = (number switch
        {
            Entity.Sinf => MathS.Cos(complement),
            Entity.Cosf => MathS.Sin(complement),
            Entity.Tanf => MathS.Cotan(complement),
            _ => MathS.Tan(complement),
        }).InnerSimplified;

        return other.Nodes.Any(node => node is Entity.TrigonometricFunction) ? simplified : other;
    }

    /// <summary>
    /// Whether a number and what AngouriMath made of it are the same.
    /// </summary>
    private bool HaveSameValue(Entity number, Entity simplified)
    {
        // The cosine of a small fraction of a turn is the root of a polynomial with small coefficients, and so is what AngouriMath
        // knows for it. Two such numbers never agree in dozens of digits without being the same:
        if (number is Entity.TrigonometricFunction && number.DirectChildren is [var angle] && this.MultipleOf(MathS.pi, 0, angle) is { } multiple && multiple.Denominator.Integer <= MAX_DENOMINATOR_OF_ANGLE)
            return NumericCheck.AreEqual(number, simplified) is NumericCheckOutcome.PASSED;

        if (!doubtfulValues.HasLeft || !NumericEvaluator.IsZero(number - simplified, doubtfulValues))
            return false;

        this.IsCertain = false;
        return true;
    }

    /// <summary>
    /// Reads e^(i*pi/4) as cos(pi/4) + i * sin(pi/4), where AngouriMath knows both.
    /// </summary>
    /// <returns>The number, or null when it is no such power, or AngouriMath knows one of the two only as a function.</returns>
    private ExactFraction? ReadTurn(Entity expression)
    {
        if (expression is not Entity.Powf(Entity.Constant { Name: "e" }, var exponent) || this.MultipleOf(MathS.pi, ExactTerm.IMAGINARY_UNIT, exponent) is not { } multiple)
            return null;

        // Whole turns change nothing:
        var denominator = multiple.Denominator.Integer!.Value;
        var angle = Entity.Number.Rational.Create(BigInteger.Remainder(multiple.Numerator.Integer!.Value, TWO * denominator).ToEInteger(), denominator.ToEInteger()) * MathS.pi;
        var cosine = this.Read(MathS.Cos(angle));
        var sine = this.Read(MathS.Sin(angle));
        return cosine.HasUnknowns || sine.HasUnknowns ? null : fractions.Add(cosine, fractions.Multiply(this.RootOfInteger(BigInteger.MinusOne)!, sine));
    }

    /// <summary>
    /// How many times a constant, and i when asked for, a number is, such as 3/4 for 3*i*pi/4.
    /// </summary>
    /// <param name="constant">The constant, such as pi.</param>
    /// <param name="roots">The roots which stand next to it, such as ExactTerm.IMAGINARY_UNIT, or 0 for none.</param>
    /// <param name="number">The number.</param>
    /// <returns>The rational multiple, or null when the number is no such multiple.</returns>
    /// <exception cref="MathComputationException">The number divides by 0, or takes too much work.</exception>
    public ExactFraction? MultipleOf(Entity constant, ulong roots, Entity number)
    {
        var value = this.Read(number);
        if (value.IsZero)
            return value;

        if (value.Denominator.Integer is null || value.Numerator.Terms.Count != 1)
            return null;

        var (term, coefficient) = value.Numerator.Terms.Single();
        return term.Roots == roots && term.Monomial.Unknowns.ToList() is [var unknown] && term.Monomial.ExponentOf(unknown) == 1 && ring.Unknowns[unknown].Expression.Equals(constant)
            ? value with { Numerator = ExactPolynomial.Of(coefficient) }
            : null;
    }

    private static string Show(Entity expression) => expression.ToString().Shorten(MAX_SHOWN_LENGTH);
}