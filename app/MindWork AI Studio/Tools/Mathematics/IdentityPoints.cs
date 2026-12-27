using AngouriMath;
using AngouriMath.Core;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Evaluates both sides of an equality at fixed points of a domain.
/// </summary>
/// <remarks>
/// A proof and a counterexample are only as good as the values behind them, so IdentityProver checks each of
/// them here. A point counts only when it is certain that both sides have a value there:<br/>
/// - The conditions of both sides hold, e.g., x >= 0 for sqrt(x) over the real numbers. At x = 0.61,
///   sqrt(x - 1) * sqrt(x - 2) has a value which is not real, and says nothing about real numbers.<br/>
/// - Over the real numbers, both values are real, unless the expressions contain i themselves.<br/>
/// - Where numbers may be complex, no power takes a real root of a negative number. AngouriMath evaluates
///   (-8)^(1/3) to -2, but the principal value is 1 + sqrt(3) * i, and x^y * x^z = x^(y + z) would fail for a
///   mixture of both.<br/>
/// - There is no integral: AngouriMath takes the difference of an antiderivative at the bounds, which may jump
///   between them.<br/><br/>
/// Unlike NumericCheck, which checks results at positive points, it takes points of either sign, and over the
/// complex numbers points of all four quadrants, since equalities such as sqrt(x^2) = x hold for positive
/// numbers alone. The points are fixed, so the same question gets the same answer every time.<br/><br/>
/// Call it inside a computation of MathComputationService.
/// </remarks>
public sealed class IdentityPoints
{
    /// <summary>
    /// How many points a comparison takes: half of them are positive numbers, for formulas which hold for those alone.
    /// </summary>
    private const int COMPARED_POINTS = 12;

    /// <summary>
    /// At how many points both sides must have a value, so that their agreement says something.
    /// </summary>
    private const int MIN_COMPARED_POINTS = 3;

    private const int PRECISION = 50;

    /// <summary>
    /// The precision which tells a difference from rounding.
    /// </summary>
    private const int HIGH_PRECISION = 100;

    /// <summary>
    /// How often a difference has to exceed what the higher precision changes.
    /// </summary>
    private static readonly EDecimal MIN_CERTAINTY = EDecimal.FromString("1e10");

    /// <summary>
    /// The largest difference which passes for rounding, where both sides are nothing but rounding.
    /// </summary>
    private static readonly EDecimal MAX_ROUNDING = EDecimal.FromString("1e-30");

    /// <summary>
    /// The factors which turn a positive number into each quadrant of the complex numbers; each has the absolute value 1.
    /// </summary>
    private static readonly Entity[] TURNS =
    [
        TurnOf(3, 4, 5),
        TurnOf(-5, 12, 13),
        TurnOf(-4, -3, 5),
        TurnOf(12, -5, 13),
    ];

    /// <summary>
    /// The factors for points further out, where, e.g., ln(x - 5) or sqrt(-x - 20) have a value.
    /// </summary>
    private static readonly int[] FURTHER_SCALES = [10, -10, 100, -100];

    private readonly Entity left;

    private readonly Entity right;

    private readonly Domain domain;

    private readonly IReadOnlyList<Entity.Variable> variables;

    private readonly bool containsComplexNumbers;

    /// <summary>
    /// Where both sides have a value, or null when no point can be judged.
    /// </summary>
    private readonly Entity? condition;

    private bool? haveACommonValue;

    /// <summary>
    /// Prepares the evaluation of both sides.
    /// </summary>
    /// <param name="left">One expression.</param>
    /// <param name="right">The other expression.</param>
    /// <param name="domain">The numbers the variables stand for, real or complex.</param>
    public IdentityPoints(Entity left, Entity right, Domain domain)
    {
        this.left = left;
        this.right = right;
        this.domain = domain;
        this.variables = [..MathVariables.FreeIn(left).Concat(MathVariables.FreeIn(right)).Distinct().OrderBy(variable => variable.Name, StringComparer.Ordinal)];

        var nodes = left.Nodes.Concat(right.Nodes).ToList();
        this.containsComplexNumbers = nodes.Any(node => node is Entity.Number.Complex and not Entity.Number.Real);
        this.condition = nodes.Any(node => node is Entity.Integralf) ? null : ConditionOf(left, right, domain);
    }

    /// <summary>
    /// The condition under which two expressions both have a value.
    /// </summary>
    /// <param name="left">One expression.</param>
    /// <param name="right">The other expression.</param>
    /// <param name="domain">The numbers the variables stand for, real or complex.</param>
    /// <returns>The condition, which is true for expressions with a value everywhere, or null when it cannot be told.</returns>
    public static Entity? ConditionOf(Entity left, Entity right, Domain domain)
    {
        try
        {
            var condition = new Entity.Andf(left.DomainConditionIn(domain), right.DomainConditionIn(domain)).InnerSimplified;

            // The condition of a sum or a limit may name the variable which runs in it, such as k, and then says nothing about a point:
            var variables = MathVariables.FreeIn(left).Concat(MathVariables.FreeIn(right)).ToHashSet();
            return MathVariables.FreeIn(condition).All(variables.Contains) ? condition : null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether there is a point at which both sides have a value.
    /// </summary>
    /// <remarks>
    /// Without one, an equality is empty: AngouriMath proves 1/0 = 1/0 as well.
    /// </remarks>
    public bool HaveACommonValue() => this.haveACommonValue ??= this.ComparedPoints().Concat(this.FurtherPoints()).Any(point => this.ValuesAt(point, PRECISION) is not null);

    /// <summary>
    /// Compares both sides at the fixed points, until they differ at one of them.
    /// </summary>
    /// <returns>Whether they agree, and where they differ.</returns>
    public IdentityComparison Compare()
    {
        var agreements = 0;
        foreach (var point in this.ComparedPoints())
        {
            if (this.ValuesAt(point, PRECISION) is not { } values)
                continue;

            this.haveACommonValue = true;
            if (AreCertainlyClose(values))
            {
                agreements++;
                continue;
            }

            if (this.ValuesAt(point, HIGH_PRECISION) is not { } preciseValues)
                continue;

            if (DifferenceBetween(point, values, preciseValues) is { } counterexample)
                return new(NumericCheckOutcome.FAILED, counterexample);

            if (IsOnlyRounding(preciseValues))
                agreements++;
        }

        var enough = this.variables.Count == 0 ? 1 : MIN_COMPARED_POINTS;
        return new(agreements >= enough ? NumericCheckOutcome.PASSED : NumericCheckOutcome.NOT_POSSIBLE);
    }

    /// <summary>
    /// The values of both sides at a point, when they certainly differ there.
    /// </summary>
    /// <param name="point">The value of each variable.</param>
    /// <returns>The counterexample, or null when both sides agree, one of them has no value, or it cannot be told.</returns>
    public IdentityCounterexample? DifferenceAt(IReadOnlyDictionary<Entity.Variable, Entity> point) =>
        this.ValuesAt(point, PRECISION) is { } values && this.ValuesAt(point, HIGH_PRECISION) is { } preciseValues ? DifferenceBetween(point, values, preciseValues) : null;

    /// <summary>
    /// Tells from the values at both precisions whether both sides certainly differ.
    /// </summary>
    /// <remarks>
    /// Exact values are compared as such. Others count as different only when their distance is far larger than what
    /// twice the digits change about them, so neither rounding nor terms which cancel pass for a difference.
    /// </remarks>
    private static IdentityCounterexample? DifferenceBetween(IReadOnlyDictionary<Entity.Variable, Entity> point, PointValues values, PointValues preciseValues)
    {
        var counterexample = new IdentityCounterexample(point, preciseValues.Left, preciseValues.Right);
        if (preciseValues.AreExact)
            return preciseValues.Left.Equals(preciseValues.Right) ? null : counterexample;

        var context = EContext.ForPrecision(HIGH_PRECISION);
        var change = NumericCheck.DistanceBetween(values.Left, preciseValues.Left, context).Add(NumericCheck.DistanceBetween(values.Right, preciseValues.Right, context), context);
        var distance = NumericCheck.DistanceBetween(preciseValues.Left, preciseValues.Right, context);
        return !distance.IsZero && distance.CompareTo(change.Multiply(MIN_CERTAINTY, context)) > 0 ? counterexample : null;
    }

    /// <summary>
    /// Whether two values agree so far that no higher precision is needed. Next to 0, only an exact value tells.
    /// </summary>
    private static bool AreCertainlyClose(PointValues values)
    {
        if (values.AreExact)
            return values.Left.Equals(values.Right);

        return !NumericCheck.IsZero(values.Left) && !NumericCheck.IsZero(values.Right) && NumericCheck.AreClose(values.Left, values.Right);
    }

    /// <summary>
    /// Whether both sides come out as the same number but for their rounding, as sin(2*x) - 2*sin(x)*cos(x) does next to 0.
    /// </summary>
    private static bool IsOnlyRounding(PointValues preciseValues) =>
        NumericCheck.DistanceBetween(preciseValues.Left, preciseValues.Right, EContext.ForPrecision(HIGH_PRECISION)).CompareTo(MAX_ROUNDING) <= 0;

    /// <summary>
    /// The values of both sides at a point, or null when the point does not count, see the remarks of the class.
    /// </summary>
    private PointValues? ValuesAt(IReadOnlyDictionary<Entity.Variable, Entity> point, int precision)
    {
        if (this.condition is null)
            return null;

        try
        {
            using var context = MathS.Settings.DecimalPrecisionContext.Set(EContext.ForPrecision(precision));
            var leftHere = NumericCheck.Substitute(this.left, point);
            var rightHere = NumericCheck.Substitute(this.right, point);

            // The checks below evaluate parts of both sides, whose size nothing has bounded so far:
            MathGuards.CheckValueAtPoint(leftHere);
            MathGuards.CheckValueAtPoint(rightHere);
            if (!NumericCheck.Substitute(this.condition, point).Evaled.Equals(Entity.Boolean.True))
                return null;

            if ((this.domain is Domain.Complex || this.containsComplexNumbers) && (TakesRealRootOfNegative(leftHere) || TakesRealRootOfNegative(rightHere)))
                return null;

            if (NumericCheck.ValueOf(leftHere) is not { } leftValue || NumericCheck.ValueOf(rightHere) is not { } rightValue)
                return null;

            if (this.domain is Domain.Real && !this.containsComplexNumbers && !(leftValue.ImaginaryPart.EDecimal.IsZero && rightValue.ImaginaryPart.EDecimal.IsZero))
                return null;

            return ExactValueOf(leftHere) is { } exactLeft && ExactValueOf(rightHere) is { } exactRight
                ? new(exactLeft, exactRight, true)
                : new(leftValue, rightValue, false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// The exact value of a side at a point, or null when it was or may have been rounded.
    /// </summary>
    /// <remarks>
    /// Only arithmetic with rational numbers is exact for certain. What AngouriMath returns does not tell: it gives
    /// 10^159 + sin(1) at 100 digits as an integer, since none of these digits lies behind the decimal point.
    /// </remarks>
    private static Entity.Number.Complex? ExactValueOf(Entity substituted) => substituted.Nodes.All(IsExactArithmetic) ? NumericEvaluator.ExactValueOf(substituted) : null;

    private static bool IsExactArithmetic(Entity node) => node is Entity.Number.Complex { RealPart: Entity.Number.Rational, ImaginaryPart: Entity.Number.Rational } or Entity.Sumf or Entity.Minusf or Entity.Mulf or Entity.Divf or Entity.Powf(_, Entity.Number.Integer);

    /// <summary>
    /// Whether a part raises a negative number to a fraction with an odd denominator, such as 1/3.
    /// </summary>
    private static bool TakesRealRootOfNegative(Entity expression) => expression.Nodes.OfType<Entity.Powf>().Any(power =>
        power.Exponent.Evaled is Entity.Number.Rational and not Entity.Number.Integer
        && !((Entity.Number.Rational)power.Exponent.Evaled).ERational.ToLowestTerms().Denominator.IsEven
        && power.Base.Evaled is Entity.Number.Real { EDecimal.IsNegative: true });

    /// <summary>
    /// The points of a comparison. Expressions without variables have a single one, which is empty.
    /// </summary>
    private IEnumerable<IReadOnlyDictionary<Entity.Variable, Entity>> ComparedPoints()
    {
        for (var point = 0; point < (this.variables.Count == 0 ? 1 : COMPARED_POINTS); point++)
        {
            var number = point;
            yield return this.PointWith(point, index => this.TurnAt(number, index));
        }
    }

    /// <summary>
    /// The factor of a variable at a point of a comparison: 1 for the first half of the points, and then one which
    /// makes the number negative, or turns it into another quadrant of the complex numbers.
    /// </summary>
    /// <remarks>
    /// Several variables take different signs and quadrants at the same point, since an equality such as
    /// abs(x + y) = abs(x) + abs(y) holds as long as they agree. A single variable is always negative.
    /// </remarks>
    private Entity TurnAt(int point, int index)
    {
        if (point < COMPARED_POINTS / 2)
            return 1;

        if (this.domain is Domain.Complex)
            return TURNS[(point + index) % TURNS.Length];

        return index % 2 == 0 || point >= COMPARED_POINTS * 3 / 4 ? -1 : 1;
    }

    /// <summary>
    /// More points at which both sides may have a value, tried only to find any: further out, and 0 for all variables.
    /// </summary>
    private IEnumerable<IReadOnlyDictionary<Entity.Variable, Entity>> FurtherPoints()
    {
        if (this.variables.Count == 0)
            yield break;

        foreach (var scale in FURTHER_SCALES)
            for (var point = 0; point < MIN_COMPARED_POINTS; point++)
                yield return this.PointWith(point, _ => scale);

        yield return this.PointWith(0, _ => 0);
    }

    private Dictionary<Entity.Variable, Entity> PointWith(int point, Func<int, Entity> factorOf)
    {
        var sample = NumericCheck.SampleAssignment(point, this.variables);
        var values = new Dictionary<Entity.Variable, Entity>(this.variables.Count);
        for (var index = 0; index < this.variables.Count; index++)
            values[this.variables[index]] = (sample[this.variables[index]] * factorOf(index)).InnerSimplified;

        return values;
    }

    private static Entity TurnOf(int real, int imaginary, int size) => Entity.Number.Complex.Create(Entity.Number.Rational.Create(real, size), Entity.Number.Rational.Create(imaginary, size));

    /// <summary>
    /// The values of both sides at a point.
    /// </summary>
    private sealed record PointValues(Entity.Number.Complex Left, Entity.Number.Complex Right, bool AreExact);
}