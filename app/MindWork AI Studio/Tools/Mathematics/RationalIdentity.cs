using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Proves or refutes exactly that two expressions made of sums, products, quotients, and integer powers are equal.
/// </summary>
/// <remarks>
/// The rules of AngouriMath prove no polynomial identity, not even (x + 1)^2 = x^2 + 2*x + 1, see
/// AngouriMathProofBehaviorTests. This proof uses none of them. It reads both sides as fractions of
/// polynomials, so they are equal wherever both have a value exactly when the polynomial
/// P = numerator(left) * denominator(right) - numerator(right) * denominator(left) is zero. A polynomial of
/// degree d_1 in its first unknown, d_2 in its second, and so on, which is zero on a whole grid of
/// d_1 + 1 by d_2 + 1 by ... values, is zero everywhere. Hence, the proof computes P at every point of such a
/// grid, with integers only: numerator and denominator are kept apart, so nothing is divided or rounded.<br/><br/>
/// Every other part, such as sin(x), sqrt(x), pi, or i, counts as an unknown of its own. That is enough for
/// a proof, since an equality which holds for all values of sin(x) holds for its actual ones, too. It is not
/// enough for a refutation: sin(x)^2 + cos(x)^2 = 1 fails for unknowns, but is true. Only an equality
/// between variables and rational numbers alone is therefore refuted.<br/><br/>
/// An expression without any value, such as 1/(1/0), may still read as a fraction with one, so
/// IdentityProver evaluates both sides as well before it believes an answer.
/// </remarks>
public sealed class RationalIdentity
{
    private readonly List<Step> steps = [];

    private readonly Dictionary<Entity, int> stepOfPart = [];

    private readonly List<Entity> unknowns = [];

    private RationalIdentity()
    {
    }

    /// <summary>
    /// Proves or refutes that two expressions are equal wherever both have a value.
    /// </summary>
    /// <remarks>
    /// The condition of a result, as in x + 1 provided not x - 1 = 0, is left aside; the caller checks that a
    /// counterexample meets it.
    /// </remarks>
    /// <param name="left">One expression.</param>
    /// <param name="right">The other expression.</param>
    /// <returns>The answer; undecided when the expressions are neither, or too large for MathLimits.</returns>
    public static IdentityProof Decide(Entity left, Entity right)
    {
        double remainingDigits = MathLimits.MAX_IDENTITY_DIGITS;
        return Decide(left, right, ref remainingDigits);
    }

    /// <summary>
    /// Proves or refutes that two expressions are equal wherever both have a value, as one of several proofs which share a limit.
    /// </summary>
    /// <param name="left">One expression.</param>
    /// <param name="right">The other expression.</param>
    /// <param name="remainingDigits">How many digits all of these proofs may still compute. The proof takes its share from it.</param>
    /// <returns>The answer; undecided when the expressions are neither, or too large for MathLimits or the remaining digits.</returns>
    public static IdentityProof Decide(Entity left, Entity right, ref double remainingDigits)
    {
        // The product of matrices depends on the order of its factors, which a polynomial does not:
        if (left.Nodes.Concat(right.Nodes).Any(node => node is Entity.Matrix))
            return IdentityProof.UNDECIDED;

        var identity = new RationalIdentity();
        if (identity.Read(left) is not { } leftStep || identity.Read(right) is not { } rightStep)
            return IdentityProof.UNDECIDED;

        return identity.DecideOnGrid(leftStep, rightStep, ref remainingDigits);
    }

    /// <summary>
    /// Reads an expression into steps, each of which computes a numerator and a denominator from those before it.
    /// </summary>
    /// <returns>The step which computes the expression, or null when a part of it is no number.</returns>
    private int? Read(Entity part)
    {
        if (part is Entity.Providedf provided)
            return this.Read(provided.Expression);

        if (this.stepOfPart.TryGetValue(part, out var known))
            return known;

        var step = part switch
        {
            Entity.Number.Rational number => new Step(StepKind.NUMBER) { Numerator = number.ERational.Numerator, Denominator = number.ERational.Denominator },
            Entity.Sumf(var first, var second) => this.ReadBoth(StepKind.SUM, first, second),
            Entity.Minusf(var first, var second) => this.ReadBoth(StepKind.DIFFERENCE, first, second),
            Entity.Mulf(var first, var second) => this.ReadBoth(StepKind.PRODUCT, first, second),
            Entity.Divf(var first, var second) => this.ReadBoth(StepKind.QUOTIENT, first, second),
            Entity.Powf(var powerBase, Entity.Number.Integer exponent) when IsReadableExponent(exponent.EInteger) => this.ReadPower(powerBase, exponent.EInteger.ToInt32Checked()),

            // Neither of them is a number, and an unknown function may return anything:
            Entity.Statement or Entity.Set or Entity.Lambda or Entity.Application => null,

            _ => this.ReadUnknown(part),
        };

        if (step is null)
            return null;

        this.steps.Add(step);
        return this.stepOfPart[part] = this.steps.Count - 1;
    }

    /// <summary>
    /// Whether a power is read as a product. The power of 0 is not, since 0^0 has no value; a larger one exceeds the grid anyway.
    /// </summary>
    private static bool IsReadableExponent(EInteger exponent) => !exponent.IsZero && exponent.Abs().CompareTo(MathLimits.MAX_IDENTITY_POINTS) <= 0;

    private Step? ReadBoth(StepKind kind, Entity first, Entity second) => this.Read(first) is { } firstStep && this.Read(second) is { } secondStep
        ? new Step(kind) { First = firstStep, Second = secondStep }
        : null;

    private Step? ReadPower(Entity powerBase, int exponent) => this.Read(powerBase) is { } baseStep
        ? new Step(StepKind.POWER) { First = baseStep, Exponent = exponent }
        : null;

    private Step ReadUnknown(Entity part)
    {
        this.unknowns.Add(part);
        return new Step(StepKind.UNKNOWN) { Unknown = this.unknowns.Count - 1 };
    }

    private IdentityProof DecideOnGrid(int left, int right, ref double remainingDigits)
    {
        //
        // How many values each unknown takes: one more than the degree of P in it.
        //
        var valueCounts = new int[this.unknowns.Count];
        double points = 1;
        for (var unknown = 0; unknown < valueCounts.Length; unknown++)
        {
            var degree = this.DegreeIn(unknown, left, right);
            points *= degree + 1;
            if (points > MathLimits.MAX_IDENTITY_POINTS)
                return IdentityProof.UNDECIDED;

            valueCounts[unknown] = (int)degree + 1;
        }

        //
        // About how many digits the steps compute at one point, at most. A 1, such as the denominator of an integer,
        // counts as none, since it stays a 1 in any power:
        //
        double digits = 0;
        this.SizeOfDifference(left, right, step => Math.Log10(LargestValue(valueCounts[step.Unknown])), number => number.Abs().CompareTo(1) <= 0 ? 0 : number.GetDigitCountAsInt64(), size => digits += size);
        if (digits * points > Math.Min(MathLimits.MAX_IDENTITY_DIGITS, remainingDigits))
            return IdentityProof.UNDECIDED;

        remainingDigits -= digits * points;
        var isRational = this.unknowns.All(unknown => unknown is Entity.Variable and not Entity.Constant);
        var numerators = new EInteger[this.steps.Count];
        var denominators = new EInteger[this.steps.Count];
        var values = new int[valueCounts.Length];
        var isZeroEverywhere = true;
        var hasAValue = false;
        for (var point = 0; point < (int)points; point++)
        {
            var rest = point;
            for (var unknown = 0; unknown < values.Length; unknown++)
            {
                values[unknown] = ValueAt(rest % valueCounts[unknown]);
                rest /= valueCounts[unknown];
            }

            this.ComputeAt(values, numerators, denominators);
            var bothHaveAValue = !denominators[left].IsZero && !denominators[right].IsZero;
            hasAValue |= bothHaveAValue;
            if (numerators[left].Multiply(denominators[right]).Equals(numerators[right].Multiply(denominators[left])))
                continue;

            // For other unknowns, the difference shows nothing: sin(x) and cos(x) cannot take any two values at once.
            if (!isRational)
                return IdentityProof.UNDECIDED;

            isZeroEverywhere = false;
            if (bothHaveAValue)
                return new(IdentityVerdict.REFUTED, new(this.PointOf(values), FractionOf(left), FractionOf(right)));
        }

        return isZeroEverywhere && hasAValue ? IdentityProof.PROVED : IdentityProof.UNDECIDED;

        Entity.Number.Complex FractionOf(int step) => Entity.Number.Rational.Create(ERational.Create(numerators[step], denominators[step]));
    }

    /// <summary>
    /// The degree of P in one unknown, at most.
    /// </summary>
    private double DegreeIn(int unknown, int left, int right) => this.SizeOfDifference(left, right, step => step.Unknown == unknown ? 1 : 0, _ => 0);

    private Dictionary<Entity.Variable, Entity> PointOf(int[] values)
    {
        var point = new Dictionary<Entity.Variable, Entity>(values.Length);
        for (var unknown = 0; unknown < values.Length; unknown++)
            point[(Entity.Variable)this.unknowns[unknown]] = Entity.Number.Integer.Create(values[unknown]);

        return point;
    }

    /// <summary>
    /// The values an unknown takes, in their order: 2, -1, 3, -2, 4, -3, and so on.
    /// </summary>
    /// <remarks>
    /// 0 and 1 are left out, since many expressions which differ agree there, or have no value.
    /// </remarks>
    private static int ValueAt(int index) => index % 2 == 0 ? index / 2 + 2 : -(index + 1) / 2;

    private static int LargestValue(int valueCount) => valueCount / 2 + 2;

    /// <summary>
    /// Bounds a size of P, such as its degree in an unknown or its digits, from the sizes of the unknowns and the numbers.
    /// </summary>
    /// <remarks>
    /// A degree and a number of digits grow alike: they add up in a product, are multiplied by the exponent of a
    /// power, and take the larger one in a sum, whose terms are brought to a common denominator before.
    /// </remarks>
    /// <param name="left">The step which computes the left side.</param>
    /// <param name="right">The step which computes the right side.</param>
    /// <param name="sizeOfUnknown">The size of an unknown.</param>
    /// <param name="sizeOfNumber">The size of an integer.</param>
    /// <param name="visit">Gets the size of the numerator and the denominator of every step together.</param>
    /// <returns>The size of P.</returns>
    private double SizeOfDifference(int left, int right, Func<Step, double> sizeOfUnknown, Func<EInteger, double> sizeOfNumber, Action<double>? visit = null)
    {
        var numerators = new double[this.steps.Count];
        var denominators = new double[this.steps.Count];
        for (var index = 0; index < this.steps.Count; index++)
        {
            var step = this.steps[index];
            switch (step.Kind)
            {
                case StepKind.NUMBER:
                    numerators[index] = sizeOfNumber(step.Numerator);
                    denominators[index] = sizeOfNumber(step.Denominator);
                    break;

                case StepKind.UNKNOWN:
                    numerators[index] = sizeOfUnknown(step);
                    break;

                case StepKind.SUM or StepKind.DIFFERENCE:
                    numerators[index] = Math.Max(numerators[step.First] + denominators[step.Second], numerators[step.Second] + denominators[step.First]);
                    denominators[index] = denominators[step.First] + denominators[step.Second];
                    break;

                case StepKind.PRODUCT:
                    numerators[index] = numerators[step.First] + numerators[step.Second];
                    denominators[index] = denominators[step.First] + denominators[step.Second];
                    break;

                case StepKind.QUOTIENT:
                    numerators[index] = numerators[step.First] + denominators[step.Second];
                    denominators[index] = denominators[step.First] + numerators[step.Second];
                    break;

                case StepKind.POWER:
                    var factor = Math.Abs(step.Exponent);
                    numerators[index] = factor * (step.Exponent > 0 ? numerators : denominators)[step.First];
                    denominators[index] = factor * (step.Exponent > 0 ? denominators : numerators)[step.First];
                    break;
            }

            visit?.Invoke(numerators[index] + denominators[index]);
        }

        return Math.Max(numerators[left] + denominators[right], numerators[right] + denominators[left]);
    }

    private void ComputeAt(int[] values, EInteger[] numerators, EInteger[] denominators)
    {
        for (var index = 0; index < this.steps.Count; index++)
        {
            var step = this.steps[index];
            switch (step.Kind)
            {
                case StepKind.NUMBER:
                    numerators[index] = step.Numerator;
                    denominators[index] = step.Denominator;
                    break;

                case StepKind.UNKNOWN:
                    numerators[index] = EInteger.FromInt32(values[step.Unknown]);
                    denominators[index] = EInteger.One;
                    break;

                case StepKind.SUM:
                    numerators[index] = numerators[step.First].Multiply(denominators[step.Second]).Add(numerators[step.Second].Multiply(denominators[step.First]));
                    denominators[index] = denominators[step.First].Multiply(denominators[step.Second]);
                    break;

                case StepKind.DIFFERENCE:
                    numerators[index] = numerators[step.First].Multiply(denominators[step.Second]).Subtract(numerators[step.Second].Multiply(denominators[step.First]));
                    denominators[index] = denominators[step.First].Multiply(denominators[step.Second]);
                    break;

                case StepKind.PRODUCT:
                    numerators[index] = numerators[step.First].Multiply(numerators[step.Second]);
                    denominators[index] = denominators[step.First].Multiply(denominators[step.Second]);
                    break;

                case StepKind.QUOTIENT:
                    numerators[index] = numerators[step.First].Multiply(denominators[step.Second]);
                    denominators[index] = denominators[step.First].Multiply(numerators[step.Second]);
                    break;

                case StepKind.POWER:
                    var factor = Math.Abs(step.Exponent);
                    numerators[index] = (step.Exponent > 0 ? numerators : denominators)[step.First].Pow(factor);
                    denominators[index] = (step.Exponent > 0 ? denominators : numerators)[step.First].Pow(factor);
                    break;
            }
        }
    }

    /// <summary>
    /// What a step computes.
    /// </summary>
    private enum StepKind
    {
        NUMBER,
        UNKNOWN,
        SUM,
        DIFFERENCE,
        PRODUCT,
        QUOTIENT,
        POWER,
    }

    /// <summary>
    /// One part of the expressions, computed from the parts before it.
    /// </summary>
    private sealed record Step(StepKind Kind)
    {
        /// <summary>
        /// The step which computes the first operand, or the base of a power.
        /// </summary>
        public int First { get; init; }

        /// <summary>
        /// The step which computes the second operand.
        /// </summary>
        public int Second { get; init; }

        /// <summary>
        /// The exponent of a power, never 0.
        /// </summary>
        public int Exponent { get; init; }

        /// <summary>
        /// Which unknown it is, from zero.
        /// </summary>
        public int Unknown { get; init; } = -1;

        /// <summary>
        /// The numerator of a number.
        /// </summary>
        public EInteger Numerator { get; init; } = EInteger.Zero;

        /// <summary>
        /// The denominator of a number.
        /// </summary>
        public EInteger Denominator { get; init; } = EInteger.One;
    }
}