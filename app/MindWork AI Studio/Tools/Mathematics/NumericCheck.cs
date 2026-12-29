using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Checks numerically whether two expressions are equal, at fixed sample points.
/// </summary>
/// <remarks>
/// A symbolic answer is only as good as the library which gave it, and AngouriMath changes answers
/// between releases. The tools therefore check what they can: a simplification against its input, an
/// antiderivative by its derivative, a solution by inserting it.<br/><br/>
/// The sample points are exact rationals between 0.6 and 2.3, so a polynomial is evaluated exactly,
/// however much its terms cancel, and everything else at 50 digits. They are fixed, so the same
/// question gets the same answer every time; the providers cache a conversation from its beginning.
/// A point where either side has no value, such as a pole, is skipped. Agreement at the points
/// supports the equality; it does not prove it.<br/><br/>
/// A derivative is compared with the central difference of its function, over a step of 1e-20 at 60
/// digits. The index of a family of solutions takes three integers of its set instead, -1, 0, and 1 for
/// any integer, since such a solution holds for those values only.<br/><br/>
/// Call it inside a computation of MathComputationService.
/// </remarks>
public static class NumericCheck
{
    private const int SAMPLE_POINTS = 6;

    private const int MIN_VALID_POINTS = 3;

    private const int PRECISION = 50;

    /// <summary>
    /// The least precision which decides whether two values differ or only their rounding does, see HighPrecisionFor.
    /// </summary>
    private const int HIGH_PRECISION = 100;

    /// <summary>
    /// How many digits a number may have before it takes a higher precision than that.
    /// </summary>
    private const int DIGITS_OF_SHORT_NUMBERS = 10;

    /// <summary>
    /// The highest precision for the same decision.
    /// </summary>
    private const int MAX_HIGH_PRECISION = 1_000;

    /// <summary>
    /// How much of a difference may remain with the higher precision when it was nothing but rounding.
    /// </summary>
    private static readonly EDecimal MAX_REMAINING_ROUNDING = EDecimal.FromString("1e-40");

    /// <summary>
    /// The values the variables take, in hundredths: irregular, so that no point lies on a pattern
    /// such as a multiple of pi, and eleven of them, a prime, so that the variables of a point differ.
    /// </summary>
    private static readonly int[] SAMPLE_HUNDREDTHS = [61, 73, 89, 107, 119, 131, 147, 163, 179, 197, 223];

    private static readonly EDecimal TOLERANCE = EDecimal.FromString("1e-30");

    /// <summary>
    /// The precision of a derivative check: the central difference divides by its tiny step.
    /// </summary>
    /// <remarks>
    /// It suffices for a function no larger than its derivative, with 20 digits to spare. The difference
    /// of a larger one, such as 100! + sin(x) or gamma(100, x), would be lost in the rounding of its
    /// values, so the check takes one digit more for each power of ten by which the function exceeds its
    /// derivative, see DerivativePrecisionAt.
    /// </remarks>
    private const int DERIVATIVE_PRECISION = 60;

    /// <summary>
    /// The highest precision of a derivative check; a point which would need more is left out.
    /// </summary>
    private const int MAX_DERIVATIVE_PRECISION = 1_000;

    /// <summary>
    /// The step of the central difference: rounding at 60 digits costs about 1e-40 of it, and its own
    /// error, about the square of the step, 1e-40 as well.
    /// </summary>
    private static readonly Entity.Number.Rational DERIVATIVE_STEP = Entity.Number.Rational.Create(EInteger.One, EInteger.FromInt32(10).Pow(20));

    private static readonly Entity.Number.Rational TWO_DERIVATIVE_STEPS = Entity.Number.Rational.Create(EInteger.FromInt32(2), EInteger.FromInt32(10).Pow(20));

    private static readonly EDecimal DERIVATIVE_TOLERANCE = EDecimal.FromString("1e-20");

    /// <summary>
    /// The integers an index of a family of solutions may take, in the order they are tried.
    /// </summary>
    private static readonly int[] INDEX_CANDIDATES = [-1, 0, 1, 2, -2, 3, -3];

    /// <summary>
    /// How many integers of its set an index takes across the sample points.
    /// </summary>
    private const int INDEX_VALUES = 3;

    /// <summary>
    /// Checks whether two expressions agree at every sample point where both have a value.
    /// </summary>
    /// <remarks>
    /// A condition of AngouriMath, as in x + 1 provided not x - 1 = 0, is left aside on both sides:
    /// the expressions are compared where they have a value.
    /// </remarks>
    /// <param name="left">One expression.</param>
    /// <param name="right">The other expression.</param>
    /// <returns>What the check found.</returns>
    public static NumericCheckOutcome AreEqual(Entity left, Entity right) => AreEqual(left, right, []);

    /// <summary>
    /// Checks whether two expressions agree at every sample point where both have a value, with the indices of a
    /// family of solutions taking integers of their sets.
    /// </summary>
    /// <param name="left">One expression.</param>
    /// <param name="right">The other expression.</param>
    /// <param name="indices">The indices which occur freely in the expressions, e.g., n for any integer.</param>
    /// <param name="condition">Where the expressions have to be equal, or null for everywhere.</param>
    /// <returns>What the check found; not possible when an index takes none of the integers tried.</returns>
    public static NumericCheckOutcome AreEqual(Entity left, Entity right, IReadOnlyList<SolutionIndex> indices, Entity? condition = null)
    {
        left = WithoutCondition(left);
        right = WithoutCondition(right);
        var variables = MathVariables.FreeIn(left).Concat(MathVariables.FreeIn(right)).Distinct().OrderBy(variable => variable.Name, StringComparer.Ordinal).ToArray();
        var indexValues = IndexValues(indices);
        if (indexValues.Values.Any(values => values.Count == 0))
            return NumericCheckOutcome.NOT_POSSIBLE;

        using var precision = MathS.Settings.DecimalPrecisionContext.Set(PrecisionContexts.Of(PRECISION));
        var validPoints = 0;

        // Without variables, every sample point would be the same:
        var points = variables.Length == 0 ? 1 : SAMPLE_POINTS;
        for (var point = 0; point < points; point++)
        {
            var assignment = SampleAssignment(point, variables, indexValues);
            if (condition is not null)
            {
                // The condition sqrt(a^2) = -a leaves only negative values:
                assignment = WithOtherSigns(assignment, [..variables.Where(variable => !indexValues.ContainsKey(variable))]).FirstOrDefault(candidate => !IsViolated(condition, candidate));
                if (assignment is null)
                    continue;
            }

            var leftValue = ValueAt(left, assignment);
            var rightValue = ValueAt(right, assignment);
            if (leftValue is null || rightValue is null)
                continue;

            validPoints++;
            if (!AreClose(leftValue, rightValue, TOLERANCE) && !DifferOnlyByRounding(left, right, assignment, DistanceBetween(leftValue, rightValue, EContext.ForPrecision(PRECISION))))
                return NumericCheckOutcome.FAILED;
        }

        return validPoints >= Math.Min(points, MIN_VALID_POINTS) ? NumericCheckOutcome.PASSED : NumericCheckOutcome.NOT_POSSIBLE;
    }

    /// <summary>
    /// Whether two expressions agree at any point, among them negative ones, such as sqrt(a^2) and a.
    /// </summary>
    /// <param name="left">One expression.</param>
    /// <param name="right">The other expression.</param>
    /// <param name="indices">The indices which occur freely in the expressions, e.g., n for any integer.</param>
    /// <returns>True, when a point was found.</returns>
    public static bool AgreeSomewhere(Entity left, Entity right, IReadOnlyList<SolutionIndex> indices)
    {
        var indexValues = IndexValues(indices);
        if (indexValues.Values.Any(values => values.Count == 0))
            return false;

        using var precision = MathS.Settings.DecimalPrecisionContext.Set(PrecisionContexts.Of(PRECISION));
        var variables = MathVariables.FreeIn(left).Concat(MathVariables.FreeIn(right)).Distinct().OrderBy(variable => variable.Name, StringComparer.Ordinal).ToArray();
        return Enumerable.Range(0, SAMPLE_POINTS)
            .SelectMany(point => WithOtherSigns(SampleAssignment(point, variables, indexValues), [..variables.Where(variable => !indexValues.ContainsKey(variable))]))
            .Any(assignment => ValueAt(left, assignment) is { } leftValue && ValueAt(right, assignment) is { } rightValue && AreClose(leftValue, rightValue));
    }

    /// <summary>
    /// A sample point, whose values are positive, followed by the same point with all of its values negative, and with every second one.
    /// </summary>
    private static IEnumerable<Dictionary<Entity.Variable, Entity>> WithOtherSigns(Dictionary<Entity.Variable, Entity> assignment, IReadOnlyList<Entity.Variable> variables)
    {
        yield return assignment;
        if (variables.Count > 0)
            yield return variables.Aggregate(assignment, (negated, variable) => With(negated, variable, -assignment[variable]));

        if (variables.Count > 1)
            yield return variables.Index().Where(pair => pair.Index % 2 == 0).Aggregate(assignment, (negated, pair) => With(negated, pair.Item, -assignment[pair.Item]));
    }

    /// <summary>
    /// The precision which decides whether two expressions differ at a point or only their rounding does.
    /// </summary>
    /// <remarks>
    /// Next to 0, the rounding of large terms which cancel exceeds any tolerance, e.g., for a root which makes one of twenty
    /// factors 0. With 50 digits more, it shrinks to about 1e-50 of itself, while a real difference stays. Long numbers use up
    /// digits before any of them is certain: like 99 - 70 * sqrt(2), which is about 0.005, a difference of two terms with n
    /// digits may begin only n digits behind the point.
    /// </remarks>
    /// <param name="left">One expression.</param>
    /// <param name="right">The other expression.</param>
    /// <returns>The number of digits.</returns>
    public static int HighPrecisionFor(Entity left, Entity right) => (int)Math.Min(HIGH_PRECISION + 2 * Math.Max(Math.Max(ExpressionSize.LongestNumberOf(left), ExpressionSize.LongestNumberOf(right)) - DIGITS_OF_SHORT_NUMBERS, 0), MAX_HIGH_PRECISION);

    /// <summary>
    /// The precisions at which two values are compared until they agree. In most cases, they do so long before the highest one, in a fraction of the time.
    /// </summary>
    /// <remarks>
    /// Only the highest one tells that they do not: at the others, they may still differ by their rounding.
    /// </remarks>
    /// <param name="highPrecision">What HighPrecisionFor returned.</param>
    /// <returns>The numbers of digits, in ascending order. The last one is the highest precision.</returns>
    public static IEnumerable<int> PrecisionsUpTo(int highPrecision)
    {
        for (var digits = HIGH_PRECISION; digits < highPrecision; digits *= 2)
            yield return digits;

        yield return highPrecision;
    }

    /// <summary>
    /// Whether the difference of two values all but disappears with more digits.
    /// </summary>
    private static bool DifferOnlyByRounding(Entity left, Entity right, IReadOnlyDictionary<Entity.Variable, Entity> assignment, EDecimal distance)
    {
        var highPrecision = HighPrecisionFor(left, right);
        foreach (var digits in PrecisionsUpTo(highPrecision))
        {
            var context = PrecisionContexts.Of(digits);
            using var precision = MathS.Settings.DecimalPrecisionContext.Set(context);

            // Where terms cancel, too few digits leave a divisor of 0:
            if (ValueAt(left, assignment) is not { } leftValue || ValueAt(right, assignment) is not { } rightValue)
                continue;

            // Rounding may still hide a difference as long as it is larger than the tolerance itself:
            var remaining = DistanceBetween(leftValue, rightValue, context);
            var isGone = remaining.CompareTo(distance.Multiply(MAX_REMAINING_ROUNDING, context)) <= 0;
            if (AreClose(leftValue, rightValue, TOLERANCE) || isGone && (digits == highPrecision || remaining.CompareTo(TOLERANCE) <= 0))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Checks whether one expression is the derivative of another, by a central difference at each sample point.
    /// </summary>
    /// <remarks>
    /// Where neither the function nor its derivative is real, a difference between both says nothing: a root and an
    /// arcsine, as in 1 / sqrt(1 - x^2) and arcsin(x) beyond x = 1, may have continued on different branches, although
    /// the derivative is right wherever it is real. Such a point is left out, further points take its place, and only
    /// those with real values count then.
    /// </remarks>
    /// <param name="derivative">The claimed derivative.</param>
    /// <param name="function">The function.</param>
    /// <param name="variable">The variable of the derivative.</param>
    /// <returns>What the check found.</returns>
    public static NumericCheckOutcome IsDerivativeOf(Entity derivative, Entity function, Entity.Variable variable)
    {
        derivative = WithoutCondition(derivative);
        function = WithoutCondition(function);
        var variables = MathVariables.FreeIn(derivative).Concat(MathVariables.FreeIn(function)).Append(variable).Distinct().OrderBy(free => free.Name, StringComparer.Ordinal).ToArray();

        using var precision = MathS.Settings.DecimalPrecisionContext.Set(PrecisionContexts.Of(DERIVATIVE_PRECISION));
        var validPoints = 0;
        var realPoints = 0;
        var hasDifferentBranches = false;
        for (var point = 0; point < (hasDifferentBranches ? SAMPLE_HUNDREDTHS.Length : SAMPLE_POINTS); point++)
        {
            var assignment = SampleAssignment(point, variables);
            var at = assignment[variable];
            var claimed = ValueAt(derivative, assignment);
            var value = ValueAt(function, assignment);
            if (claimed is null || value is null)
                continue;

            var digits = DerivativePrecisionAt(value, claimed);
            if (digits > MAX_DERIVATIVE_PRECISION)
                continue;

            using var pointPrecision = MathS.Settings.DecimalPrecisionContext.Set(PrecisionContexts.Of(digits));
            var above = ValueAt(function, With(assignment, variable, (at + DERIVATIVE_STEP).InnerSimplified));
            var below = ValueAt(function, With(assignment, variable, (at - DERIVATIVE_STEP).InnerSimplified));
            if (above is null || below is null)
                continue;

            var difference = NumericEvaluator.EvaluateAt(((Entity)above - below) / TWO_DERIVATIVE_STEPS, digits);
            var isReal = IsReal(claimed) || IsReal(value);
            if (AreClose(claimed, difference, DERIVATIVE_TOLERANCE))
            {
                validPoints++;
                realPoints += isReal ? 1 : 0;
            }
            else if (isReal)
                return NumericCheckOutcome.FAILED;
            else
                hasDifferentBranches = true;
        }

        return (hasDifferentBranches ? realPoints : validPoints) >= MIN_VALID_POINTS ? NumericCheckOutcome.PASSED : NumericCheckOutcome.NOT_POSSIBLE;
    }

    /// <summary>
    /// The precision a central difference needs at a point: DERIVATIVE_PRECISION, and one digit more for each
    /// power of ten by which the function exceeds its derivative.
    /// </summary>
    /// <remarks>
    /// Rounding to p digits changes each value of the function by about 10^-p of it, which the division by
    /// the step of 1e-20 enlarges to 10^(20 - p) of it. To stay within DERIVATIVE_TOLERANCE of the derivative,
    /// p has to exceed 40 plus the decimal logarithm of their ratio; DERIVATIVE_PRECISION keeps 20 digits
    /// more. Against a derivative of 0, the tolerance is absolute.
    /// </remarks>
    private static int DerivativePrecisionAt(Entity.Number.Complex value, Entity.Number.Complex derivative)
    {
        var ratio = DecimalLogarithmOfSize(value) - (IsZero(derivative) ? 0 : DecimalLogarithmOfSize(derivative));
        return DERIVATIVE_PRECISION + (int)Math.Max(0, Math.Ceiling(ratio));
    }

    /// <summary>
    /// The decimal logarithm of the larger part of a number, roughly, also beyond the range of a double.
    /// </summary>
    private static double DecimalLogarithmOfSize(Entity.Number.Complex number)
    {
        var size = EDecimal.Max(number.RealPart.EDecimal.Abs(), number.ImaginaryPart.EDecimal.Abs());
        if (size.IsZero)
            return double.NegativeInfinity;

        return size.Exponent.ToInt64Checked() + size.Mantissa.Abs().GetDigitCountAsInt64() - 1;
    }

    /// <summary>
    /// The values of the variables at one sample point.
    /// </summary>
    /// <param name="point">The number of the point, from zero.</param>
    /// <param name="variables">The variables, in a fixed order.</param>
    /// <returns>Each variable with its exact value.</returns>
    public static IReadOnlyDictionary<Entity.Variable, Entity> SampleAssignment(int point, IReadOnlyList<Entity.Variable> variables) => SampleAssignment(point, variables, new Dictionary<Entity.Variable, IReadOnlyList<Entity>>());

    /// <summary>
    /// The values of the variables at one sample point, where the indices of a family of solutions take integers of their sets.
    /// </summary>
    /// <param name="point">The number of the point, from zero.</param>
    /// <param name="variables">The variables, in a fixed order.</param>
    /// <param name="indices">The indices among the variables.</param>
    /// <returns>Each variable with its exact value; an index which takes none of the integers tried is left out.</returns>
    public static IReadOnlyDictionary<Entity.Variable, Entity> SampleAssignment(int point, IReadOnlyList<Entity.Variable> variables, IReadOnlyList<SolutionIndex> indices) => SampleAssignment(point, variables, IndexValues(indices));

    /// <summary>
    /// The integers each index takes, at most INDEX_VALUES of them.
    /// </summary>
    private static Dictionary<Entity.Variable, IReadOnlyList<Entity>> IndexValues(IReadOnlyList<SolutionIndex> indices)
    {
        var values = new Dictionary<Entity.Variable, IReadOnlyList<Entity>>(indices.Count);
        foreach (var index in indices)
            values[index.Variable] = [..INDEX_CANDIDATES.Where(index.Takes).Take(INDEX_VALUES).Select(Entity (candidate) => Entity.Number.Integer.Create(candidate))];

        return values;
    }

    private static Dictionary<Entity.Variable, Entity> SampleAssignment(int point, IReadOnlyList<Entity.Variable> variables, IReadOnlyDictionary<Entity.Variable, IReadOnlyList<Entity>> indexValues)
    {
        var assignment = new Dictionary<Entity.Variable, Entity>(variables.Count);
        for (var index = 0; index < variables.Count; index++)
        {
            // An index takes integers of its set, since a family of solutions holds only there:
            if (indexValues.TryGetValue(variables[index], out var values))
            {
                if (values.Count > 0)
                    assignment[variables[index]] = values[(point + index) % values.Count];

                continue;
            }

            var hundredths = SAMPLE_HUNDREDTHS[(point * 3 + index * 5) % SAMPLE_HUNDREDTHS.Length];
            assignment[variables[index]] = Entity.Number.Rational.Create(hundredths, 100);
        }

        return assignment;
    }

    private static Dictionary<Entity.Variable, Entity> With(IReadOnlyDictionary<Entity.Variable, Entity> assignment, Entity.Variable variable, Entity value) => new(assignment) { [variable] = value };

    /// <summary>
    /// The value of an expression with its variables replaced, or null when it has none there.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <param name="assignment">The value of each variable.</param>
    /// <returns>The value, or null for no value, an infinite one, one MathGuards.CheckValueAtPoint refuses, or one AngouriMath cannot evaluate.</returns>
    public static Entity.Number.Complex? ValueAt(Entity expression, IReadOnlyDictionary<Entity.Variable, Entity> assignment)
    {
        try
        {
            return ValueOf(Substitute(expression, assignment));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether a condition does not hold at a point.
    /// </summary>
    /// <param name="condition">The condition, such as not x = 0.</param>
    /// <param name="assignment">The value of each variable.</param>
    /// <returns>True only when AngouriMath can tell.</returns>
    public static bool IsViolated(Entity condition, IReadOnlyDictionary<Entity.Variable, Entity> assignment)
    {
        try
        {
            return Substitute(condition, assignment).Evaled is Entity.Boolean holds && !(bool)holds;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>
    /// Puts the values of the variables into an expression.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <param name="assignment">The value of each variable.</param>
    /// <returns>The expression with the values in place of the variables.</returns>
    public static Entity Substitute(Entity expression, IReadOnlyDictionary<Entity.Variable, Entity> assignment) => assignment.Aggregate(expression, (substituted, pair) => substituted.Substitute(pair.Key, pair.Value));

    /// <summary>
    /// The value of an expression whose variables were replaced.
    /// </summary>
    /// <param name="substituted">The expression without variables.</param>
    /// <returns>The value, or null for no value or an infinite one.</returns>
    /// <exception cref="Exception">MathGuards.CheckValueAtPoint refuses the value, or AngouriMath cannot evaluate it.</exception>
    public static Entity.Number.Complex? ValueOf(Entity substituted)
    {
        // A value of a variable may make a factorial or a power too large to be computed exactly, as x = 2.23 in
        // (10^6 * x)!, or take a special function beyond its limits, as in gamma(1/2, 1000 * x). The check comes
        // first, since IsEvaluable already computes the exact value:
        MathGuards.CheckValueAtPoint(substituted);
        if (!NumericEvaluator.IsEvaluable(substituted))
            return null;

        //
        // A polynomial at a sample point stays exact. Anything else is evaluated: while AngouriMath simplifies, it
        // takes a value below 1e-16 for 0, so it gives 2 + sin(1/10^20) as exactly 2. A real root of a negative number,
        // such as (-8)^(1/3), is the exception, since evaluating it gives the complex root. An exact 0 is evaluated as
        // well: simplifying takes a value below about 1e-1000 for 0, and up to version 2.6.0, it took a tiny value such
        // as 6.62607015e-34 * sin(0.61) for 0 at this precision, see AngouriMathBehaviorTests:
        //
        var exact = NumericEvaluator.IsExactArithmetic(substituted) || RealRoots.OccurIn(substituted)
            ? NumericEvaluator.ExactValueOf(substituted)
            : null;

        var number = exact is not null && !IsZero(exact) ? exact : NumericEvaluator.EvaluateAt(substituted, MathS.Settings.DecimalPrecisionContext.Value.Precision.ToInt32Checked());
        return IsFinite(number) ? number : null;
    }

    private static Entity WithoutCondition(Entity expression) => expression is Entity.Providedf provided ? provided.Expression : expression;

    private static bool IsFinite(Entity.Number.Complex number) => IsFinite(number.RealPart.EDecimal) && IsFinite(number.ImaginaryPart.EDecimal);

    /// <summary>
    /// Whether a number is 0.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <returns>True for 0, but not for a value which only comes close to it.</returns>
    public static bool IsZero(Entity.Number.Complex number) => number.RealPart.EDecimal.IsZero && number.ImaginaryPart.EDecimal.IsZero;

    /// <summary>
    /// Whether a number is real, apart from the rounding noise of its imaginary part.
    /// </summary>
    private static bool IsReal(Entity.Number.Complex number) => number.ImaginaryPart.EDecimal.Abs().CompareTo(TOLERANCE.Multiply(EDecimal.Max(EDecimal.One, number.RealPart.EDecimal.Abs()), EContext.ForPrecision(PRECISION))) <= 0;

    private static bool IsFinite(EDecimal value) => !value.IsNaN() && !value.IsInfinity();

    /// <summary>
    /// Whether two values agree within the tolerance of a comparison at PRECISION digits.
    /// </summary>
    /// <param name="left">One value.</param>
    /// <param name="right">The other value.</param>
    /// <returns>True when they agree; next to 0, the tolerance is absolute.</returns>
    public static bool AreClose(Entity.Number.Complex left, Entity.Number.Complex right) => AreClose(left, right, TOLERANCE);

    /// <summary>
    /// How far apart two numbers lie, as the sum of the distances of their parts, also beyond the range of a double.
    /// </summary>
    /// <param name="first">One number.</param>
    /// <param name="second">The other number.</param>
    /// <param name="context">The precision to compute with.</param>
    /// <returns>The distance.</returns>
    public static EDecimal DistanceBetween(Entity.Number.Complex first, Entity.Number.Complex second, EContext context) =>
        first.RealPart.EDecimal.Subtract(second.RealPart.EDecimal, context).Abs().Add(first.ImaginaryPart.EDecimal.Subtract(second.ImaginaryPart.EDecimal, context).Abs(), context);

    private static bool AreClose(Entity.Number.Complex left, Entity.Number.Complex right, EDecimal tolerance)
    {
        var context = EContext.ForPrecision(PRECISION);
        var difference = DistanceBetween(left, right, context);
        var leftSize = left.RealPart.EDecimal.Abs().Add(left.ImaginaryPart.EDecimal.Abs(), context);
        var rightSize = right.RealPart.EDecimal.Abs().Add(right.ImaginaryPart.EDecimal.Abs(), context);

        //
        // Against 0, the tolerance is absolute: an expression whose terms cancel, such as sin(2*x) - 2*sin(x)*cos(x),
        // comes only as close as its rounding noise. Between two other values, it is relative, so that tiny values,
        // such as those of a formula with the Planck constant, are still told apart:
        //
        var scale = leftSize.IsZero || rightSize.IsZero ? EDecimal.One : EDecimal.Max(leftSize, rightSize);
        return difference.CompareTo(tolerance.Multiply(scale, context)) <= 0;
    }
}