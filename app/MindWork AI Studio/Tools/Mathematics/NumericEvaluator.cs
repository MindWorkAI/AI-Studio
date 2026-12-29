using System.Globalization;

using AIStudio.Chat;

using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Evaluates an expression without variables to a number, exactly where it can, and states how many
/// of its digits are certain.
/// </summary>
/// <remarks>
/// A rational value stays exact, so 547 / 57576 comes back as that fraction. AngouriMath also returns rounded
/// values as if they were exact, so a value of anything but arithmetic counts as exact only once a computation
/// with many digits agrees, see IsConfirmed. Every other value is evaluated twice, at ten and at twenty digits beyond those asked for, and only the digits both agree
/// on are reported: AngouriMath rounds at every step, and a compound expression such as pi^4/15 loses
/// its last digits at the precision asked for, see AngouriMathBehaviorTests.<br/><br/>
/// A definite integral is integrated numerically, never by AngouriMath: its antiderivative may jump
/// between the bounds, and Evaled turns the constants inside an integral it cannot take into decimals.
/// Its value then carries the digits of a double at most. The two evaluations shift every integral
/// by its estimated error, down in one and up in the other, so the digits they agree on are those the
/// integrals vouch for, too.<br/><br/>
/// These digits are measured against the whole number, so of a complex one, a part far smaller than the other may
/// still be nothing but rounding. Each part therefore has to carry the digits by itself, see WithReliableParts.<br/><br/>
/// A tiny value, such as one computed with the Planck constant, gets as many more digits as it has
/// leading zeros, see EvaluateAt.<br/><br/>
/// Call it inside a computation of MathComputationService.
/// </remarks>
public static class NumericEvaluator
{
    private const int GUARD_DIGITS = 10;

    private const int MAX_SHOWN_LENGTH = 120;

    /// <summary>
    /// The most digits an evaluation computes with. A value which needs more, because it is smaller
    /// than about 1e-900, loses its digits.
    /// </summary>
    private const int MAX_PRECISION = 1_000;

    /// <summary>
    /// The precision of a bound of an integral, which ends up as a double.
    /// </summary>
    private const int BOUND_PRECISION = 30;

    /// <summary>
    /// The precision for whatever needs values only roughly, see WithFewDigits.
    /// </summary>
    private const int ROUGH_PRECISION = 50;

    /// <summary>
    /// The precisions at which an exact value is compared with the expression it was computed from. The second one
    /// finds a difference which the first one takes for rounding.
    /// </summary>
    private static readonly int[] CONFIRMATION_PRECISIONS = [100, 400];

    /// <summary>
    /// The precisions at which the sign of a number is looked for. The first two settle nearly every number.
    /// </summary>
    private static readonly int[] SIGN_PRECISIONS = [30, 100, 400];

    /// <summary>
    /// How many zeros after the decimal point make a value, or a part of it, look like rounding at the first of these precisions.
    /// </summary>
    private const int DOUBTFUL_ZEROS = 15;

    /// <summary>
    /// The digits added, step by step, until both parts of a complex number carry their digits.
    /// </summary>
    private static readonly int[] ADDED_DIGITS_OF_PARTS = [0, 100, 400];

    /// <summary>
    /// How large a part of a complex number may still be with the most digits, measured against the other part, when it
    /// is nothing but rounding.
    /// </summary>
    /// <remarks>
    /// Rounding is smaller than the number before any digits are added, and shrinks by one power of ten with each of them.
    /// </remarks>
    private static readonly EDecimal MAX_ROUNDING_OF_PART = EDecimal.FromString("1E-390");

    /// <summary>
    /// The digits added where the sign of a tiny imaginary part decides about the value of a root or a logarithm.
    /// </summary>
    private const int DIGITS_AT_NEGATIVE_NUMBERS = 50;

    /// <summary>
    /// How many powers of ten an imaginary part may lie apart from the last digit of its number and still look like rounding, both directions together.
    /// </summary>
    /// <remarks>
    /// It is less than DIGITS_AT_NEGATIVE_NUMBERS, so a part which belongs to the number does not look like rounding a second time.
    /// </remarks>
    private const int DIGITS_OF_ROUNDING = 3 * GUARD_DIGITS;

    /// <summary>
    /// The exponent of a square root.
    /// </summary>
    private static readonly ERational HALF = ERational.Create(1, 2);

    /// <summary>
    /// The size below which AngouriMath takes a value for 0 by itself.
    /// </summary>
    private static readonly EDecimal ZERO_RANGE_OF_LIBRARY = EDecimal.FromString("1E-16");

    /// <summary>
    /// The size below which an evaluation takes a value for 0, which is far below everything it can compute.
    /// </summary>
    private static readonly EDecimal ZERO_RANGE = EDecimal.FromString("1E-2000");

    /// <summary>
    /// Evaluates an expression to a number.
    /// </summary>
    /// <param name="expression">The expression, read by MathExpressionReader.</param>
    /// <param name="digits">How many significant digits are asked for.</param>
    /// <param name="token">The cancellation token of the computation.</param>
    /// <returns>The value with its certain digits.</returns>
    /// <exception cref="MathComputationException">The expression has no numeric value, or cannot be integrated.</exception>
    public static NumericValue Evaluate(Entity expression, int digits, CancellationToken token)
    {
        RefuseWhatIsNoNumber(expression);
        MathGuards.CheckExactSize(expression);

        var integrals = new List<NumericIntegral>();
        var issues = new List<string>();
        var withPlaceholders = expression.Replace(node => node is Entity.Integralf integral ? Integrate(integral, integrals, issues, token) : node);

        var exact = integrals.Count == 0 ? ExactValueOf(expression) : null;
        if (exact is not null && !IsConfirmed(expression, exact, digits))
            exact = null;

        if (exact is not null)
            return new(exact, DecimalOf(exact, digits + GUARD_DIGITS), digits, false, null, issues);

        var substituted = Substituted(withPlaceholders, integrals, 0);
        if (!substituted.EvaluableNumerical)
            throw new MathComputationException($"'{Show(expression)}' has no value the tool can compute as a single number, as for a sum without a closed form, an infinite sum, or a matrix.");

        var central = EvaluateAt(substituted, digits + GUARD_DIGITS);
        if (IsNaN(central))
            throw new MathComputationException($"'{Show(expression)}' has no value: it evaluates to NaN, as for a division by zero, a pole, or the factorial of a negative integer.");

        if (IsInfinite(central))
        {
            issues.Add("The value is infinite.");
            return new(null, central, 0, integrals.Count > 0, null, issues);
        }

        //
        // Up to version 2.6.0, AngouriMath rounded to decimal places, so a value far below 1 kept only some of its
        // digits, and a tiny one none at all. The precision therefore grows by the leading zeros of the value, and a
        // value of zero is evaluated again with twice the digits, until MAX_PRECISION. Since version 2.7.0, a value
        // keeps its digits, and this only costs time; it stays as a safeguard. More digits cannot change an
        // integral's value of zero, which comes from the quadrature:
        //
        var shift = 0;
        var maxShift = MAX_PRECISION - digits - 2 * GUARD_DIGITS;
        while (true)
        {
            int wantedShift;
            if (!IsZero(central))
                wantedShift = LeadingZerosOf(central);
            else if (integrals.Count == 0)
                wantedShift = 2 * shift + digits + GUARD_DIGITS;
            else
                break;

            wantedShift = Math.Min(wantedShift, maxShift);
            if (wantedShift <= shift + GUARD_DIGITS)
                break;

            // The rounding of terms which cancel shrinks with every digit added, so following its zeros alone would take
            // dozens of evaluations. Doubling the digits takes a few:
            token.ThrowIfCancellationRequested();
            shift = Math.Min(Math.Max(wantedShift, 2 * shift), maxShift);
            central = EvaluateAt(substituted, digits + GUARD_DIGITS + shift);
        }

        var low = integrals.Count == 0 ? central : EvaluateAt(Substituted(withPlaceholders, integrals, -1), digits + GUARD_DIGITS + shift);
        var high = EvaluateAgainAt(Substituted(withPlaceholders, integrals, 1), digits + GUARD_DIGITS + shift, ZERO_RANGE);
        var certainDigits = MathFormatting.CountMatchingDigits(low, high, digits);
        double? estimatedError = integrals.Count == 0 ? null : MathFormatting.Distance(low, high) / 2;
        if (certainDigits > 0)
        {
            token.ThrowIfCancellationRequested();
            central = WithReliableParts(substituted, central, digits + GUARD_DIGITS + shift, certainDigits);
        }

        // With the most digits, terms which cancel leave a tiny value which is nothing but their rounding:
        if (integrals.Count == 0 && (IsZero(central) || (certainDigits == 0 && shift == maxShift)))
        {
            certainDigits = 0;
            central = Entity.Number.Integer.Zero;
            issues.Add(DescribeZero(digits + GUARD_DIGITS + shift));
        }
        else if (certainDigits == 0)
            issues.Add(string.Create(CultureInfo.InvariantCulture, $"No digit of the value is certain: it lies within about {MathFormatting.FormatDecimal(MathFormatting.Distance(low, high), 2)} of the decimal."));
        else if (certainDigits < digits)
            issues.Add(string.Create(CultureInfo.InvariantCulture, $"Only {certainDigits} of the {digits} significant digits asked for are certain, so the decimal has {certainDigits}."));

        return new(null, central, certainDigits, integrals.Count > 0, estimatedError, issues);
    }

    /// <summary>
    /// Evaluates one of many values, such as an entry of a matrix, and counts it when it takes many digits.
    /// </summary>
    /// <remarks>
    /// A value which is 0, although no simplification shows it, costs the most: on a Mac, about 200 milliseconds with the most digits.
    /// Here, 400 digits have to do for it, as for IsZero.
    /// </remarks>
    /// <param name="expression">The expression, without integrals.</param>
    /// <param name="digits">How many significant digits are asked for.</param>
    /// <param name="doubtfulValues">Counts the values which take many digits.</param>
    /// <param name="token">The cancellation token of the computation.</param>
    /// <returns>The value with its certain digits.</returns>
    /// <exception cref="MathComputationException">The expression has no numeric value, or the call has too many values which take many digits.</exception>
    public static NumericValue Evaluate(Entity expression, int digits, DoubtfulValues doubtfulValues, CancellationToken token)
    {
        if (IsExactArithmetic(expression) || !expression.EvaluableNumerical)
            return Evaluate(expression, digits, token);

        // A value far below its terms, or a part of a complex number far below the other one, may be nothing but rounding:
        var value = EvaluateAt(expression, SIGN_PRECISIONS[0]);
        if (IsZero(value) || LeadingZerosOf(value) >= DOUBTFUL_ZEROS)
        {
            if (IsZero(expression, doubtfulValues))
                return new(null, Entity.Number.Integer.Zero, 0, false, null, [DescribeZero(SIGN_PRECISIONS[^1])]);
        }
        else if (Math.Abs(LeadingZerosOf(value.RealPart) - LeadingZerosOf(value.ImaginaryPart)) >= DOUBTFUL_ZEROS && !value.RealPart.EDecimal.IsZero && !value.ImaginaryPart.EDecimal.IsZero)
            doubtfulValues.Count();

        return Evaluate(expression, digits, token);
    }

    private static string DescribeZero(int precision) => string.Create(CultureInfo.InvariantCulture, $"The value evaluates to 0 with {precision} digits, but the tool cannot show that it is exactly 0: a value too small for that many digits comes out as 0, too.");

    private static void RefuseWhatIsNoNumber(Entity expression)
    {
        if (expression is Entity.Statement)
            throw new MathComputationException($"'{Show(expression)}' is a statement, such as a comparison, and has no numeric value. An equation with one '=' is checked by comparing its sides.");

        if (expression is Entity.Set)
            throw new MathComputationException($"'{Show(expression)}' is a set, and has no numeric value.");

        var variables = MathVariables.FreeIn(expression).Select(variable => variable.Name).ToList();
        if (variables.Count > 0)
            throw new MathComputationException($"'{Show(expression)}' contains the variable{(variables.Count == 1 ? string.Empty : "s")} {string.Join(", ", variables)}, so it has no numeric value. compute_symbolically works with variables.");
    }

    /// <summary>
    /// The exact value of an expression when it is rational, or complex with rational parts.
    /// </summary>
    /// <remarks>
    /// The value may have been rounded unless the expression is exact arithmetic, see IsExactArithmetic:
    /// AngouriMath gives 2 + sin(1/10^20) as 2.
    /// </remarks>
    /// <param name="expression">The expression.</param>
    /// <returns>The exact value, or null for an expression without one.</returns>
    public static Entity.Number.Complex? ExactValueOf(Entity expression) => expression.InnerSimplified switch
    {
        Entity.Number.Rational rational => rational,
        Entity.Number.Complex { RealPart: Entity.Number.Rational, ImaginaryPart: Entity.Number.Rational } complex => complex,
        _ => null,
    };

    /// <summary>
    /// Whether an expression holds nothing but rational numbers, or complex ones with rational parts, and arithmetic with them.
    /// </summary>
    /// <remarks>
    /// Only then is what AngouriMath simplifies it to exact for certain. The value does not tell: AngouriMath gives
    /// 10^159 + sin(1) at 100 digits as an integer, since none of these digits lies behind the decimal point.
    /// </remarks>
    /// <param name="expression">The expression.</param>
    /// <returns>True, when the value of the expression is exact.</returns>
    public static bool IsExactArithmetic(Entity expression) => expression.Nodes.All(node => node
        is Entity.Number.Complex { RealPart: Entity.Number.Rational, ImaginaryPart: Entity.Number.Rational }
        or Entity.Sumf or Entity.Minusf or Entity.Mulf or Entity.Divf
        or Entity.Powf(_, Entity.Number.Integer));

    /// <summary>
    /// The sign of a real number, and 0 when it is 0 or cannot be told from it.
    /// </summary>
    /// <remarks>
    /// The sign of exact arithmetic is certain. Of anything else, 400 digits have to tell it from 0, as for the exact
    /// values of Evaluate, so a difference below about 1e-390 between larger numbers counts as 0.
    /// </remarks>
    /// <param name="expression">The expression, without variables and with a real value.</param>
    /// <returns>-1, 0, or 1.</returns>
    public static int SignOf(Entity expression)
    {
        if (IsExactArithmetic(expression) && expression.InnerSimplified is Entity.Number.Rational rational)
            return rational.ERational.Sign;

        // Close to a boundary such as arccos(1), a few digits more may lose the same part of a value again, so each
        // precision is compared with the next one, which has far more. Beyond MAX_PRECISION, the added digits keep both apart:
        Entity.Number.Real? previous = null;
        for (var index = 0; index < SIGN_PRECISIONS.Length; index++)
        {
            var value = EvaluateAt(expression, SIGN_PRECISIONS[index], ZERO_RANGE, index * GUARD_DIGITS).RealPart;
            if (previous is not null && !value.EDecimal.IsZero && MathFormatting.CountMatchingDigits(previous, value, GUARD_DIGITS) >= GUARD_DIGITS / 2)
                return value.EDecimal.Sign;

            previous = value;
        }

        return 0;
    }

    /// <summary>
    /// Whether a real or complex number is 0, or cannot be told from it.
    /// </summary>
    /// <remarks>
    /// SignOf looks at the real part alone, so it calls i * sqrt(2) a 0. This looks at the whole number, never at its parts:
    /// one of them may be nothing but the rounding of the other.<br/><br/>
    /// A number other than 0 takes 1 to 8 milliseconds on a Mac, but 0 itself about 40, since only the last precision settles it.
    /// </remarks>
    /// <param name="expression">The expression, without variables.</param>
    /// <param name="doubtfulValues">Counts the numbers which need the last precision.</param>
    /// <returns>True, when 400 digits do not tell the number from 0.</returns>
    /// <exception cref="MathComputationException">The call has too many of these numbers.</exception>
    public static bool IsZero(Entity expression, DoubtfulValues doubtfulValues)
    {
        if (IsExactArithmetic(expression) && expression.InnerSimplified is Entity.Number.Complex exact)
            return IsZero(exact);

        // As for SignOf, two precisions next to each other have to agree:
        Entity.Number.Complex? previous = null;
        for (var index = 0; index < SIGN_PRECISIONS.Length; index++)
        {
            if (index == SIGN_PRECISIONS.Length - 1)
                doubtfulValues.Count();

            var value = EvaluateAt(expression, SIGN_PRECISIONS[index], ZERO_RANGE, index * GUARD_DIGITS);
            if (IsNaN(value) || IsInfinite(value))
                return false;

            if (previous is not null && !IsZero(value) && MathFormatting.CountMatchingDigits(previous, value, GUARD_DIGITS) >= GUARD_DIGITS / 2)
                return false;

            previous = value;
        }

        return true;
    }

    /// <summary>
    /// The value of an expression at a precision, or null when it is 0 or nothing but rounding.
    /// </summary>
    /// <remarks>
    /// The rounding of terms which cancel changes with the precision, but the digits of a number stay.
    /// </remarks>
    private static Entity.Number.Complex? ValueOtherThanZeroAt(Entity expression, int precision)
    {
        var value = EvaluateAt(expression, precision);
        return !IsZero(value) && MathFormatting.CountMatchingDigits(value, EvaluateAgainAt(expression, precision, ZERO_RANGE), GUARD_DIGITS) >= GUARD_DIGITS / 2 ? value : null;
    }

    /// <summary>
    /// Integrates a definite integral numerically, and puts a variable of its own in its place.
    /// </summary>
    private static Entity Integrate(Entity.Integralf integral, List<NumericIntegral> integrals, List<string> issues, CancellationToken token)
    {
        if (integral.Range is not { } range)
            throw new MathComputationException($"'{Show(integral)}' has no bounds, so it has no numeric value. compute_symbolically integrates without bounds.");

        var (from, to) = range;

        if (integral.Var is not Entity.Variable variable)
            throw new MathComputationException($"'{Show(integral)}' does not integrate over a variable.");

        if (MathVariables.FreeIn(integral.Expression).Any(free => free != variable) || MathVariables.HasAny(from) || MathVariables.HasAny(to))
            throw new MathComputationException($"'{Show(integral)}' depends on the variable of an outer integral. Nested integrals are not integrated numerically.");

        var lower = BoundOf(from, integral);
        var upper = BoundOf(to, integral);
        Func<double, double> integrand;
        try
        {
            integrand = integral.Expression.Compile<double, double>(variable);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The message of AngouriMath addresses a developer, asking to call .Evaled or Simplify() first:
            throw new MathComputationException($"The integrand of '{Show(integral)}' cannot be evaluated point by point, which a numerical integration needs, e.g., since it holds gamma(a, z), a derivative, or a limit.");
        }

        var result = DoubleExponentialQuadrature.Integrate(integrand, lower, upper, token);
        switch (result.Status)
        {
            case QuadratureStatus.NO_VALUE:
                throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"The integrand of '{Show(integral)}' has no finite value at {variable.Name} = {MathFormatting.FormatDecimal(result.FailurePoint ?? double.NaN, 6)}, inside the interval of integration."));

            case QuadratureStatus.NOT_CONVERGED:
                throw new MathComputationException($"The numerical integration of '{Show(integral)}' did not settle. The integral may diverge, converge only conditionally such as sin(x)/x over [0, +oo), or have a singularity inside the interval, which a split at the singularity moves to a bound.");
        }

        // The expression has no free variables at this point, so no name can clash with one of them:
        var placeholder = MathS.Var($"Q_{integrals.Count + 1}");
        integrals.Add(new(placeholder, result.Value, Math.Max(result.EstimatedError, Math.Abs(result.Value) * Math.ScaleB(1.0, -52))));
        issues.Add(string.Create(CultureInfo.InvariantCulture, $"'{Show(integral)}' was integrated numerically, with an estimated error of {MathFormatting.FormatDecimal(result.EstimatedError, 2)}."));
        return placeholder;
    }

    private static double BoundOf(Entity bound, Entity.Integralf integral)
    {
        // A bound such as -e^(i*pi)*sqrt(2) is real, although rounding leaves it an imaginary part:
        var value = WithReliableParts(bound, EvaluateAt(bound, BOUND_PRECISION), BOUND_PRECISION, BOUND_PRECISION - GUARD_DIGITS);
        if (!value.ImaginaryPart.EDecimal.IsZero)
            throw new MathComputationException($"A bound of '{Show(integral)}' is not a real number.");

        var number = value.RealPart.EDecimal;
        if (number.IsNaN())
            throw new MathComputationException($"A bound of '{Show(integral)}' has no value.");

        if (number.IsInfinity())
            return number.IsNegative ? double.NegativeInfinity : double.PositiveInfinity;

        return number.ToDouble();
    }

    /// <summary>
    /// The expression with every integral replaced by its value, shifted by its estimated error in the given direction.
    /// </summary>
    private static Entity Substituted(Entity expression, IReadOnlyList<NumericIntegral> integrals, int direction)
    {
        // Downcasting would turn the value of a tiny integral into 0, see EvaluateAt:
        using var withoutDowncasting = MathS.Settings.DowncastingEnabled.Set(false);
        foreach (var integral in integrals)
            expression = expression.Substitute(integral.Placeholder, Entity.Number.Real.Create(EDecimal.FromDouble(integral.Value + direction * integral.Error)));

        return expression;
    }

    /// <summary>
    /// Evaluates an expression without variables to a number, with at least the given number of significant digits.
    /// </summary>
    /// <remarks>
    /// By default, AngouriMath downcasts: it turns a number which looks like an integer at the precision into that
    /// integer, and so, at 30 digits, 1.380649e-23 * 300 into 0, see AngouriMathBehaviorTests. This evaluation
    /// does without. Up to version 2.6.0, AngouriMath then rounded the quotient of two integers to as many decimal
    /// places as the precision has digits, so 21/10^50 vanished at 30 digits. The precision therefore grows by the
    /// leading zeros of the smallest fraction in the expression, up to MAX_PRECISION. Since version 2.7.0, the
    /// quotient keeps its digits; the growth stays as a safeguard.<br/><br/>
    /// By default, it also takes every value below 1e-16 for 0, whatever the precision, and so arccos of a number
    /// just below 1. This evaluation lowers that limit. It must not be lowered for simplifying: AngouriMath then
    /// throws an OverflowException, even for sqrt(2)^2.
    /// </remarks>
    /// <param name="expression">The expression, without variables.</param>
    /// <param name="precision">How many significant digits to compute with, at least.</param>
    /// <returns>The value, which may be NaN or infinite.</returns>
    public static Entity.Number.Complex EvaluateAt(Entity expression, int precision) => EvaluateAt(expression, precision, ZERO_RANGE, 0);

    /// <summary>
    /// Evaluates an expression once more, with a few digits more than EvaluateAt takes for the same precision.
    /// </summary>
    /// <remarks>
    /// The rounding of the two differs, so only the digits both agree on are certain. The digits come on top of
    /// MAX_PRECISION as well: with equally many digits, both would round in the same way and agree on every digit.
    /// </remarks>
    private static Entity.Number.Complex EvaluateAgainAt(Entity expression, int precision, EDecimal zeroRange) => EvaluateAt(expression, precision, zeroRange, GUARD_DIGITS);

    private static Entity.Number.Complex EvaluateAt(Entity expression, int precision, EDecimal zeroRange, int additionalDigits)
    {
        precision = Math.Min(precision + LeadingZerosOfFractions(expression), MAX_PRECISION) + additionalDigits;
        using var withoutDowncasting = MathS.Settings.DowncastingEnabled.Set(false);
        using var withZeroRange = MathS.Settings.PrecisionErrorZeroRange.Set(zeroRange);

        // What counts as rounding is different for EvaluateAt and EvaluateAgainAt, so they disagree about a part which only looks like it:
        return ValueWith(expression, precision, false) ?? ValueWith(expression, precision + DIGITS_AT_NEGATIVE_NUMBERS + DIGITS_OF_ROUNDING / GUARD_DIGITS * additionalDigits, true)!;
    }

    /// <summary>
    /// The value of an expression, computed with exactly so many digits.
    /// </summary>
    /// <param name="expression">The expression, without variables.</param>
    /// <param name="precision">The digits.</param>
    /// <param name="leaveOutRounding">Whether a tiny negative imaginary part of a radicand counts as rounding, see WithRoots.</param>
    /// <returns>The value, or null when there is such a part, but it does not count as rounding.</returns>
    private static Entity.Number.Complex? ValueWith(Entity expression, int precision, bool leaveOutRounding)
    {
        using var context = MathS.Settings.DecimalPrecisionContext.Set(PrecisionContexts.Of(precision));
        return WithRoots(WithReliableInverseFunctions(expression), precision, leaveOutRounding) is { } withRoots ? WithReliableTangents(withRoots).EvalNumerical() : null;
    }

    /// <summary>
    /// The expression with the values of its roots and logarithms, or null when rounding would decide about one of them.
    /// </summary>
    /// <remarks>
    /// The formula for the roots of a polynomial has the same few roots dozens of times, each within others, and AngouriMath computes them anew
    /// wherever they occur. Here, each one is computed once.<br/><br/>
    /// The square root of -2 is i * sqrt(2), but that of -2 - 10^(-30) * i is -i * sqrt(2), and the logarithm jumps in the same way. Those formulas
    /// add complex numbers whose sum is such a real one, and the rounding of its imaginary part then chose one of two roots, another one with each
    /// precision. So a negative imaginary part around the last digit is left out, once there are many more digits than asked for: one which
    /// belongs to the number, such as that above, does not lie there anymore.<br/><br/>
    /// A maximum or a minimum stays as it is: AngouriMath cannot evaluate one of roots, and the tools refuse it as an entry, but with the values
    /// of its roots it could.
    /// </remarks>
    /// <param name="expression">The expression.</param>
    /// <param name="precision">The current precision.</param>
    /// <param name="leaveOutRounding">Whether such an imaginary part is left out. Otherwise, there is no expression with it.</param>
    private static Entity? WithRoots(Entity expression, int precision, bool leaveOutRounding)
    {
        if (!expression.Nodes.Any(node => ArgumentOf(node) is not null) || expression.Nodes.Any(node => node is Entity.Maxf or Entity.Minf))
            return expression;

        var hasRounding = false;
        var known = new Dictionary<Entity, Entity>();
        var replaced = expression.Replace(node =>
        {
            if (hasRounding && !leaveOutRounding || ArgumentOf(node) is not { } argument)
                return node;

            if (!known.TryGetValue(node, out var value))
                known[node] = value = ValueFor(node, argument);

            return value;
        });

        return hasRounding && !leaveOutRounding ? null : replaced;

        Entity? ArgumentOf(Entity node) => node switch
        {
            Entity.Powf(var radicand, Entity.Number.Rational exponent) when exponent is not Entity.Number.Integer => radicand,
            Entity.Logf(_, var antilogarithm) => antilogarithm,
            _ => null,
        };

        Entity ValueFor(Entity node, Entity argument)
        {
            // Within a sum, for example, the argument may have the variable of the sum:
            if (MathVariables.HasAny(node))
                return node;

            if (node is Entity.Powf(Entity.Number.Rational radicand, Entity.Number.Rational exponent) && exponent.ERational.CompareTo(HALF) == 0)
                return SquareRootOf(radicand.ERational, precision);

            // The parts of exact arithmetic have no rounding:
            if (!IsExactArithmetic(argument) && argument.EvaluableNumerical)
            {
                var number = argument.EvalNumerical();
                var isRounding = IsNegativeWithRounding(number, precision);
                hasRounding |= isRounding;
                Entity withoutRounding = isRounding ? number.RealPart : number;
                node = node is Entity.Logf(var logarithmBase, _) ? new Entity.Logf(logarithmBase, withoutRounding) : new Entity.Powf(withoutRounding, ((Entity.Powf)node).Exponent);
            }

            return node.EvaluableNumerical && node.EvalNumerical() is var value && !IsNaN(value) && !IsInfinite(value) ? value : node;
        }
    }

    /// <summary>
    /// Whether a number is negative but for an imaginary part below 0 which is about as large as its rounding.
    /// </summary>
    private static bool IsNegativeWithRounding(Entity.Number.Complex number, int precision)
    {
        var (real, imaginary) = (number.RealPart.EDecimal, number.ImaginaryPart.EDecimal);
        if (!real.IsFinite || !imaginary.IsFinite || !real.IsNegative || !imaginary.IsNegative || imaginary.IsZero)
            return false;

        var largest = real.Abs().ScaleByPowerOfTen(GUARD_DIGITS - precision);
        return imaginary.Abs().CompareTo(largest) <= 0 && imaginary.Abs().CompareTo(largest.ScaleByPowerOfTen(-DIGITS_OF_ROUNDING)) >= 0;
    }

    /// <summary>
    /// Whether AngouriMath can evaluate an expression without variables to a number, which may be NaN or infinite.
    /// </summary>
    /// <remarks>
    /// AngouriMath computes the value to answer this, with the current precision. Here, a few digits are enough.
    /// </remarks>
    /// <param name="expression">The expression.</param>
    /// <returns>False for, e.g., an infinite sum.</returns>
    public static bool IsEvaluable(Entity expression)
    {
        using var context = WithFewDigits();
        return (context is null ? expression : WithRoots(expression, ROUGH_PRECISION, true)!).EvaluableNumerical;
    }

    /// <summary>
    /// Lowers the current precision where it is high, for whatever needs values only roughly.
    /// </summary>
    /// <remarks>
    /// With a low precision, nothing changes at all: AngouriMath keeps what it computed with an expression only as long as its settings
    /// stay the same.
    /// </remarks>
    /// <returns>What brings the former precision back, or null when it was low already.</returns>
    public static IDisposable? WithFewDigits() => MathS.Settings.DecimalPrecisionContext.Value.Precision.CompareTo(ROUGH_PRECISION) > 0
        ? MathS.Settings.DecimalPrecisionContext.Set(PrecisionContexts.Of(ROUGH_PRECISION))
        : null;

    /// <summary>
    /// The square root of a rational number.
    /// </summary>
    /// <remarks>
    /// AngouriMath computes it with a series. On a Mac, that takes 14 milliseconds with 200 digits and half a second with 1,000, but the root of an
    /// integer less than one.
    /// </remarks>
    private static Entity.Number.Complex SquareRootOf(ERational radicand, int precision)
    {
        // sqrt(n/d) is sqrt(n*d)/d, and the root of an integer which is not 0 has all of its digits before the point:
        var digits = precision + GUARD_DIGITS;
        var root = (radicand.Numerator.Abs() * radicand.Denominator * EInteger.FromInt32(10).Pow(2 * digits)).Sqrt();
        Entity.Number.Real value = Entity.Number.Real.Create(EDecimal.Create(root, -digits).Divide(EDecimal.FromEInteger(radicand.Denominator), EContext.ForPrecision(precision)));
        return radicand.IsNegative ? Entity.Number.Complex.Create(Entity.Number.Integer.Zero, value) : value;
    }

    /// <summary>
    /// A complex number whose parts both carry their digits, where a part which is nothing but rounding becomes 0.
    /// </summary>
    /// <remarks>
    /// AngouriMath computes e^(i*pi) with a rounded pi, so e^(i*pi)*sqrt(2) has an imaginary part of about 1e-30 at 30
    /// digits, although its value is real. That rounding may also cover a tiny part which is there, as in
    /// e^(i*pi)*sqrt(2) + i*exp(-70). More digits tell them apart: rounding shrinks with every digit added, while the
    /// digits of a true part stay. A part which does neither stays as it is.<br/><br/>
    /// Next to rounding, a part below about 1e-390 of the other one counts as 0, as for SignOf. This costs several
    /// evaluations, two of them with many digits, so it belongs to a value which is shown, not to each point of a comparison.
    /// </remarks>
    /// <param name="expression">The expression, without variables.</param>
    /// <param name="value">Its value at the precision, of which at least one digit is certain.</param>
    /// <param name="precision">The precision of the value.</param>
    /// <param name="digits">How many digits each part has to carry.</param>
    /// <returns>The number. A real or an imaginary one comes back as it is.</returns>
    private static Entity.Number.Complex WithReliableParts(Entity expression, Entity.Number.Complex value, int precision, int digits)
    {
        if (value.RealPart.EDecimal.IsZero || value.ImaginaryPart.EDecimal.IsZero)
            return value;

        // Beyond MAX_PRECISION, the guard digits keep the evaluations apart, as in SignOf. Otherwise, rounding would agree with itself:
        var latest = value;
        for (var index = 0; index < ADDED_DIGITS_OF_PARTS.Length; index++)
        {
            var previous = latest;
            latest = EvaluateAt(expression, precision + ADDED_DIGITS_OF_PARTS[index], ZERO_RANGE, (index + 1) * GUARD_DIGITS);

            // At a jump, such as that of the logarithm at a negative number, the rounding decides about the whole number:
            if (MathFormatting.CountMatchingDigits(value, latest, digits) == 0)
                return value;

            if (AgreeInBothParts(previous, latest, digits))
                return index == 0 ? value : latest;
        }

        if (IsRounding(latest.ImaginaryPart, latest.RealPart))
            return latest.RealPart;

        // Downcasting would turn a number close to an integer into that integer, see EvaluateAt:
        using var withoutDowncasting = MathS.Settings.DowncastingEnabled.Set(false);
        return IsRounding(latest.RealPart, latest.ImaginaryPart) ? Entity.Number.Complex.Create(Entity.Number.Integer.Zero, latest.ImaginaryPart) : latest;
    }

    private static bool AgreeInBothParts(Entity.Number.Complex first, Entity.Number.Complex second, int digits) =>
        MathFormatting.CountMatchingDigits(first.RealPart.EDecimal, second.RealPart.EDecimal, digits) >= digits
        && MathFormatting.CountMatchingDigits(first.ImaginaryPart.EDecimal, second.ImaginaryPart.EDecimal, digits) >= digits;

    private static bool IsRounding(Entity.Number.Real part, Entity.Number.Real otherPart) => part.EDecimal.Abs().CompareTo(otherPart.EDecimal.Abs().Multiply(MAX_ROUNDING_OF_PART, EContext.ForPrecision(GUARD_DIGITS))) <= 0;

    /// <summary>
    /// The expression with every arccos, arcsin, arcsec, and arccosec whose value is real written with arctan.
    /// </summary>
    /// <remarks>
    /// AngouriMath computes these four through the logarithm of a complex number. At some precisions, its rounding
    /// leaves the value with an imaginary part, with half of its digits, or without any value: at 20 digits, that
    /// happened to 41 of 250 numbers such as arccos(sqrt(171/2458)). It computes arctan of a real number directly.
    /// </remarks>
    private static Entity WithReliableInverseFunctions(Entity expression) => expression.Nodes.Any(node => node is Entity.Arccosf or Entity.Arcsinf or Entity.Arcsecantf or Entity.Arccosecantf)
        ? expression.Replace(node => node switch
        {
            Entity.Arccosf(var argument) when IsBetweenMinusOneAndOne(argument) => ArccosThroughArctan(argument),
            Entity.Arcsecantf(var argument) when IsBetweenMinusOneAndOne(1 / argument) => ArccosThroughArctan(1 / argument),
            Entity.Arcsinf(var argument) when IsBetweenMinusOneAndOne(argument) => ArcsinThroughArctan(argument),
            Entity.Arccosecantf(var argument) when IsBetweenMinusOneAndOne(1 / argument) => ArcsinThroughArctan(1 / argument),

            _ => node,
        })
        : expression;

    private static Entity ArccosThroughArctan(Entity argument) => 2 * MathS.Arctan(MathS.Sqrt((1 - argument) / (1 + argument)));

    private static Entity ArcsinThroughArctan(Entity argument) => 2 * MathS.Arctan(argument / (1 + MathS.Sqrt(1 - MathS.Pow(argument, 2))));

    /// <summary>
    /// The expression with the values of the tangents and cotangents which AngouriMath has none for, although they are close to 0.
    /// </summary>
    /// <remarks>
    /// It gives no value for tan(1 / (1/pi)), but one for the tangent of the number 1 / (1/pi) evaluates to. Where that is large, the tangent may
    /// really have no value, and would get one from the rounding of its angle.
    /// </remarks>
    private static Entity WithReliableTangents(Entity expression) => expression.Nodes.Any(node => node is Entity.Tanf or Entity.Cotanf)
        ? expression.Replace(node => node is Entity.Tanf or Entity.Cotanf && node.EvaluableNumerical && IsNaN(node.EvalNumerical()) && SmallTangentOf(node) is { } value ? value : node)
        : expression;

    private static Entity? SmallTangentOf(Entity function)
    {
        var angle = function.DirectChildren[0].EvalNumerical();
        var value = (function is Entity.Tanf ? MathS.Tan(angle) : MathS.Cotan(angle)).EvalNumerical();
        return IsBetweenMinusOneAndOne(value) ? value : null;
    }

    /// <summary>
    /// Whether a part is a real number between -1 and 1. Both ends are left out: there, the formulas divide by 0, and AngouriMath has the exact value.
    /// </summary>
    private static bool IsBetweenMinusOneAndOne(Entity argument) => argument.EvaluableNumerical
        && argument.EvalNumerical() is { ImaginaryPart.EDecimal.IsZero: true } value
        && value.RealPart.EDecimal is { IsFinite: true } number
        && number.Abs().CompareTo(EDecimal.One) < 0;

    /// <summary>
    /// Whether the exact value AngouriMath gives for an expression is its value, and not a rounded one.
    /// </summary>
    /// <remarks>
    /// While it simplifies, AngouriMath takes a value below 1e-16 for 0, so 2 + sin(1/10^20) becomes 2, and a value
    /// with more digits before its decimal point than it computes with becomes an integer, as for polygamma(100, 1/3).
    /// Here, the expression and its exact value are subtracted with many digits, see ValueOtherThanZeroAt. A difference
    /// below about 1e-390 may stay unnoticed.<br/><br/>
    /// The exact value takes the real root of a negative number, so (-8)^(1/3) is -2; the evaluation has to do so as well,
    /// see RealRoots.
    /// </remarks>
    private static bool IsConfirmed(Entity expression, Entity.Number.Complex exact, int digits)
    {
        if (IsExactArithmetic(expression))
            return true;

        if (IsZero(exact) && MayBeTiny(expression, digits))
            return false;

        var difference = RealRoots.WithPositiveBases(expression) - exact;
        return CONFIRMATION_PRECISIONS.All(precision => ValueOtherThanZeroAt(difference, precision) is null);
    }

    /// <summary>
    /// Whether an exact 0 may stand for a tiny value instead.
    /// </summary>
    /// <remarks>
    /// AngouriMath simplifies a value below about 1e-1000 to 0, e.g., pi/10^1500, see AngouriMathBehaviorTests.
    /// A fraction that small, such as 1e-2000, leaves the 0 in doubt. Otherwise, a true 0, as for sin(pi),
    /// evaluates to rounding noise which changes with the precision, but a tiny value, as for exp(-3000), keeps
    /// its digits. Up to version 2.6.0, a quotient such as pi/10^1500 evaluated to 0 as well, since AngouriMath
    /// rounded it to decimal places; such a 0 stands.<br/><br/>
    /// Both evaluations keep to the limit of AngouriMath below which a value is 0.
    /// </remarks>
    private static bool MayBeTiny(Entity expression, int digits)
    {
        if (LeadingZerosOfFractions(expression) > MAX_PRECISION - digits - 2 * GUARD_DIGITS)
            return true;

        var value = EvaluateAt(expression, digits + GUARD_DIGITS, ZERO_RANGE_OF_LIBRARY, 0);
        var check = EvaluateAgainAt(expression, digits + GUARD_DIGITS, ZERO_RANGE_OF_LIBRARY);
        return !IsZero(value) && MathFormatting.CountMatchingDigits(value, check, GUARD_DIGITS) >= GUARD_DIGITS / 2;
    }

    /// <summary>
    /// How many zeros the smallest fraction of an expression has after its decimal point, e.g., 49 for 21/10^50.
    /// </summary>
    /// <remarks>
    /// The fractions are those the expression writes, such as 1e-200, and those its simplification computes, such as
    /// 21/10^50 from 3/10^50 * 7. A quotient or a power within a function counts by itself, since the simplification
    /// takes sin(1/10^50) for 0.
    /// </remarks>
    private static int LeadingZerosOfFractions(Entity expression)
    {
        // Simplifying computes the values of roots and functions along the way:
        using var context = WithFewDigits();
        return expression.Nodes
            .Concat(expression.InnerSimplified.Nodes)
            .Concat(expression.Nodes.Where(node => node is Entity.Divf or Entity.Powf && IsExactArithmetic(node)).Select(node => node.InnerSimplified))
            .OfType<Entity.Number.Complex>()
            .SelectMany(number => new[] { number.RealPart, number.ImaginaryPart })
            .OfType<Entity.Number.Rational>()
            .Select(fraction => fraction.ERational.Denominator.ToString().Length - fraction.ERational.Numerator.Abs().ToString().Length)
            .Append(0)
            .Max();
    }

    /// <summary>
    /// How many zeros a number has after its decimal point, e.g., 18 for 3.97e-19, and 0 for a number of at least 0.1.
    /// </summary>
    private static int LeadingZerosOf(Entity.Number.Complex number)
    {
        var real = number.RealPart.EDecimal;
        var imaginary = number.ImaginaryPart.EDecimal;
        var largest = real.Abs().CompareTo(imaginary.Abs()) >= 0 ? real : imaginary;
        if (largest.IsZero || largest.IsNaN() || largest.IsInfinity())
            return 0;

        var exponentOfFirstDigit = largest.Exponent.ToInt64Checked() + largest.UnsignedMantissa.ToString().Length - 1;
        return (int)Math.Clamp(-exponentOfFirstDigit - 1, 0, MAX_PRECISION);
    }

    private static bool IsZero(Entity.Number.Complex number) => number.RealPart.EDecimal.IsZero && number.ImaginaryPart.EDecimal.IsZero;

    /// <summary>
    /// An exact value as a decimal with the given number of significant digits.
    /// </summary>
    /// <remarks>
    /// AngouriMath converts a fraction to a fixed number of decimal places, so 1/10^200 would become 0,
    /// see AngouriMathBehaviorTests.
    /// </remarks>
    private static Entity.Number.Complex DecimalOf(Entity.Number.Complex exact, int precision)
    {
        var context = EContext.ForPrecision(precision);
        using var withoutDowncasting = MathS.Settings.DowncastingEnabled.Set(false);
        return Entity.Number.Complex.Create(Entity.Number.Real.Create(DecimalOf(exact.RealPart, context)), Entity.Number.Real.Create(DecimalOf(exact.ImaginaryPart, context)));
    }

    private static EDecimal DecimalOf(Entity.Number.Real part, EContext context) => part is Entity.Number.Rational fraction ? fraction.ERational.ToEDecimal(context) : part.EDecimal;

    private static bool IsNaN(Entity.Number.Complex number) => number.RealPart.EDecimal.IsNaN() || number.ImaginaryPart.EDecimal.IsNaN();

    private static bool IsInfinite(Entity.Number.Complex number) => number.RealPart.EDecimal.IsInfinity() || number.ImaginaryPart.EDecimal.IsInfinity();

    private static string Show(Entity expression) => expression.ToString().Shorten(MAX_SHOWN_LENGTH);

    /// <summary>
    /// A definite integral, integrated numerically, and the variable which stands for it.
    /// </summary>
    private sealed record NumericIntegral(Entity.Variable Placeholder, double Value, double Error);
}