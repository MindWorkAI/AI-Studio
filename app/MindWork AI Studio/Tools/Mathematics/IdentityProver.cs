using AngouriMath;
using AngouriMath.Core;
using AngouriMath.Core.Budgets;
using AngouriMath.Core.Transformations;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Proves or refutes that two expressions are equal wherever both have a value.
/// </summary>
/// <remarks>
/// It takes the ways to a proof one after the other, the most certain one first:<br/>
/// 1. RationalIdentity, which decides fractions and polynomials exactly.<br/>
/// 2. The rules of AngouriMath, which also know functions, such as sin(x)^2 + cos(x)^2 = 1.<br/>
/// 3. Where the caller accepts conditions, simplifying the difference of both sides to 0, which knows more, such
///    as sin(2*x) = 2*sin(x)*cos(x), but applies rules which hold only under conditions it does not name.<br/><br/>
/// None of them is believed alone. A proof counts only when both sides have a value somewhere, and a
/// counterexample only when IdentityPoints confirms it, since AngouriMath refutes true equalities over the complex
/// numbers, see AngouriMathProofBehaviorTests. When the values contradict a proof, the equality stays undecided.<br/><br/>
/// What bounds a proof is the size of the expressions and a number of steps, never the time, so the same question
/// gets the same answer on every computer. The limits hold for all proofs of one prover together: make one for each
/// call of a tool. Never ask MathS.AreEqual directly.<br/><br/>
/// Call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="domain">The numbers the variables stand for, real or complex.</param>
/// <param name="acceptsConditions">Whether a proof may use rules which hold only under conditions, see IdentityVerdict.PROVED_UNDER_CONDITIONS.</param>
/// <param name="logger">Hears about proofs which the values contradict.</param>
public sealed class IdentityProver(Domain domain, bool acceptsConditions, ILogger logger)
{
    /// <summary>
    /// The points at which AngouriMath looks for a counterexample over the real numbers, see AngouriMathProofBehaviorTests.
    /// </summary>
    private static readonly Entity[] REAL_POINTS = [Fraction(7, 5), Fraction(-3, 7), Fraction(13, 4), Fraction(-11, 5), Fraction(2, 9), Fraction(-5, 3)];

    /// <summary>
    /// The points over the complex numbers, which begin with those over the real numbers.
    /// </summary>
    private static readonly Entity[] COMPLEX_POINTS =
    [
        ..REAL_POINTS,
        Entity.Number.Complex.Create(Fraction(2, 3), Fraction(5, 4)),
        Entity.Number.Complex.Create(Fraction(-7, 6), Fraction(1, 3)),
        Entity.Number.Complex.Create(Fraction(1, 5), Fraction(-9, 7)),
        Entity.Number.Complex.Create(Fraction(-2, 7), Fraction(19, 5)),
    ];

    /// <summary>
    /// How many points further along the next variable starts.
    /// </summary>
    private const int POINTS_BETWEEN_VARIABLES = 5;

    private double remainingExactDigits = MathLimits.MAX_IDENTITY_DIGITS_PER_CALL;

    private int remainingNodes = MathLimits.MAX_IDENTITY_PROOF_NODES;

    private long remainingSteps = MathLimits.MAX_IDENTITY_PROOF_STEPS;

    private int remainingComparedNodes = MathLimits.MAX_IDENTITY_COMPARED_NODES;

    /// <summary>
    /// Proves or refutes that two expressions are equal wherever both have a value.
    /// </summary>
    /// <param name="left">One expression.</param>
    /// <param name="right">The other expression.</param>
    /// <returns>The answer, with a counterexample for a refuted equality.</returns>
    public IdentityProof Prove(Entity left, Entity right)
    {
        var points = new IdentityPoints(left, right, domain);
        var exact = RationalIdentity.Decide(left, right, ref this.remainingExactDigits);
        if (exact.Verdict is IdentityVerdict.PROVED)
            return points.HaveACommonValue() ? IdentityProof.PROVED : IdentityProof.UNDECIDED;

        if (exact.Counterexample is { } exactCounterexample && points.DifferenceAt(exactCounterexample.Point) is { } exactDifference)
            return Refuted(exactDifference);

        // Neither a proof nor a counterexample counts without the values, so there is nothing left to ask without them:
        var nodes = left.Nodes.Count() + right.Nodes.Count();
        if (this.remainingComparedNodes <= 0)
            return IdentityProof.UNDECIDED;

        this.remainingComparedNodes -= Math.Max(nodes, MathLimits.MIN_IDENTITY_COMPARED_NODES);
        var answer = this.AskLibrary(left, right, nodes);
        if (answer?.Witness is { } witness && points.DifferenceAt(witness) is { } difference)
            return Refuted(difference);

        var isProved = answer is { Verdict: EqualityVerdict.Equal, Justification: Soundness.Sound };
        var comparison = points.Compare();
        if (comparison.Counterexample is { } counterexample)
        {
            // Rules which hold only under conditions may well fail somewhere. The others may not, so either the proof or the values are wrong:
            if (!isProved)
                return Refuted(counterexample);

            logger.LogWarning("The values of two expressions contradict a proof of AngouriMath that they are equal, so the equality stays undecided.");
            return IdentityProof.UNDECIDED;
        }

        if (isProved && points.HaveACommonValue())
            return IdentityProof.PROVED;

        if (acceptsConditions && points.HaveACommonValue() && (answer is { Verdict: EqualityVerdict.Equal } || DifferenceSimplifiesToZero(left, right)))
            return IdentityProof.PROVED_UNDER_CONDITIONS;

        return IdentityProof.UNDECIDED with { IsNumericallyEqual = comparison.Outcome is NumericCheckOutcome.PASSED };
    }

    private static IdentityProof Refuted(IdentityCounterexample counterexample) => new(IdentityVerdict.REFUTED, counterexample);

    /// <summary>
    /// Asks AngouriMath for a proof by its rules or for a counterexample.
    /// </summary>
    /// <returns>The answer, or null when the limits forbid the question or AngouriMath fails at it.</returns>
    private EqualityAnswer? AskLibrary(Entity left, Entity right, int nodes)
    {
        if (nodes > this.remainingNodes || this.remainingSteps <= 0 || !this.MayEvaluateAtPointsOfLibrary(left, right))
            return null;

        this.remainingNodes -= nodes;
        try
        {
            var answer = MathS.AreEqual(left, right, new WorkBudget { Steps = this.remainingSteps }, acceptsConditions ? Soundness.SoundUnderAssumptions : Soundness.Sound, domain);
            this.remainingSteps -= answer.Budget.Steps;
            return answer;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether both sides can be evaluated wherever AngouriMath looks for a counterexample.
    /// </summary>
    /// <remarks>
    /// It checks no size there, nor its cancellation token: at x = 7/5, (10^6 * x)! is the factorial of 1,400,000.
    /// </remarks>
    private bool MayEvaluateAtPointsOfLibrary(Entity left, Entity right)
    {
        var points = domain is Domain.Complex ? COMPLEX_POINTS : REAL_POINTS;
        var variables = MathVariables.FreeIn(left).Concat(MathVariables.FreeIn(right)).Distinct().OrderBy(variable => variable.Name, StringComparer.Ordinal).ToArray();
        try
        {
            for (var point = 0; point < (variables.Length == 0 ? 1 : points.Length); point++)
            {
                var leftHere = left;
                var rightHere = right;
                for (var index = 0; index < variables.Length; index++)
                {
                    var value = points[(point + index * POINTS_BETWEEN_VARIABLES) % points.Length];
                    leftHere = leftHere.Substitute(variables[index], value);
                    rightHere = rightHere.Substitute(variables[index], value);
                }

                MathGuards.CheckValueAtPoint(leftHere);
                MathGuards.CheckValueAtPoint(rightHere);
            }

            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>
    /// Whether AngouriMath simplifies the difference of both sides to 0.
    /// </summary>
    private static bool DifferenceSimplifiesToZero(Entity left, Entity right)
    {
        var difference = left - right;
        if (difference.Nodes.Count() > MathLimits.MAX_IDENTITY_SIMPLIFICATION_NODES || DenominatorsOf(difference).Distinct().Count() > MathLimits.MAX_IDENTITY_SIMPLIFICATION_DENOMINATORS)
            return false;

        try
        {
            MathGuards.CheckExactSize(difference);
            MathGuards.CheckExpansion(difference);
            var simplified = difference.Simplify();
            return (simplified is Entity.Providedf provided ? provided.Expression : simplified).Equals(Entity.Number.Integer.Zero);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>
    /// The denominators with variables in an expression, also those which a function or a negative exponent hides.
    /// </summary>
    private static IEnumerable<Entity> DenominatorsOf(Entity expression) => expression.Nodes
        .Select(node => node switch
        {
            Entity.Divf(_, var denominator) => denominator,
            Entity.Powf(var powerBase, Entity.Number.Real { EDecimal.IsNegative: true }) => powerBase,
            Entity.Tanf or Entity.Cotanf or Entity.Secantf or Entity.Cosecantf => node,
            _ => null,
        })
        .OfType<Entity>()
        .Where(MathVariables.HasAny);

    private static Entity.Number.Rational Fraction(int numerator, int denominator) => Entity.Number.Rational.Create(numerator, denominator);
}