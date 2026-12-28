using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;
using AngouriMath.Core;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Decides whether the entries of vectors and matrices are real.
/// </summary>
/// <remarks>
/// AngouriMath computes e^(i*pi) with a rounded pi, so the value of e^(i*pi)*sqrt(2) has a tiny imaginary part, although the
/// number is real. That of sqrt(2) + i/10^30 is tiny as well, but there. Neither its size nor its share of the number tells them
/// apart. Roots do so exactly. For everything else, more digits do: the digits of an imaginary part which is there stay the same,
/// while those of rounding change.<br/><br/>
/// Make one for each call of a tool, and call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="doubtfulValues">Counts the entries which take hundreds of digits.</param>
/// <param name="logger">Hears about proofs which contradict the values of the expressions.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class RealEntryTest(DoubtfulValues doubtfulValues, ILogger logger, CancellationToken token)
{
    /// <summary>
    /// The precisions whose imaginary parts are compared.
    /// </summary>
    private const int PRECISION = 40;

    private const int HIGHER_PRECISION = 70;

    /// <summary>
    /// How many digits of both imaginary parts have to agree. Those of rounding agree in one or two at most.
    /// </summary>
    private const int MIN_MATCHING_DIGITS = 5;

    /// <summary>
    /// The digits asked for when only the evaluation of NumericEvaluator, with its hundreds of digits, settles it.
    /// </summary>
    private const int DIGITS = 15;

    private readonly Dictionary<Entity, bool> known = [];

    /// <summary>
    /// Whether an expression is real when its variables are, as far as its parts without variables tell.
    /// </summary>
    /// <param name="expression">The entry, as VectorEntryReader returned it.</param>
    /// <returns>False, when a part without variables is not real, such as i or sqrt(-2).</returns>
    /// <exception cref="MathComputationException">The call has more doubtful values than MathLimits.MAX_DOUBTFUL_VALUES.</exception>
    public bool IsReal(Entity expression)
    {
        if (expression is Entity.Number.Real or Entity.Variable)
            return true;

        if (MathVariables.HasAny(expression))
            return expression.DirectChildren.All(this.IsReal);

        if (this.known.TryGetValue(expression, out var isReal))
            return isReal;

        return this.known[expression] = this.IsExactlyReal(expression) ?? this.IsRealByItsDigits(expression);
    }

    /// <summary>
    /// Decides about an expression of fractions, i, and square roots of fractions.
    /// </summary>
    /// <returns>The answer, or null for any other expression.</returns>
    private bool? IsExactlyReal(Entity expression)
    {
        if (!expression.Nodes.All(node => node is Entity.Number.Complex or Entity.Sumf or Entity.Minusf or Entity.Mulf or Entity.Divf or Entity.Powf))
            return null;

        try
        {
            var value = new ExactArithmetic(Domain.Complex, doubtfulValues, logger, token).Reader.Read(expression);
            return value.HasUnknowns ? null : value.Numerator.Terms.Keys.All(term => (term.Roots & ExactTerm.IMAGINARY_UNIT) == 0);
        }
        catch (MathComputationException)
        {
            // Too large for exact arithmetic, but maybe not for its digits:
            return null;
        }
    }

    private bool IsRealByItsDigits(Entity expression)
    {
        if (ImaginaryPartAt(expression, PRECISION) is not { } imaginaryPart)
            return false;

        if (imaginaryPart.EDecimal.IsZero)
            return true;

        if (ImaginaryPartAt(expression, HIGHER_PRECISION) is { } morePrecise && MathFormatting.CountMatchingDigits(imaginaryPart.EDecimal, morePrecise.EDecimal, MIN_MATCHING_DIGITS) >= MIN_MATCHING_DIGITS)
            return false;

        doubtfulValues.Count();
        return NumericEvaluator.Evaluate(expression, DIGITS, token).Value.ImaginaryPart.EDecimal.IsZero;
    }

    /// <summary>
    /// The imaginary part of an expression, or null when it has no value as a single number.
    /// </summary>
    private static Entity.Number.Real? ImaginaryPartAt(Entity expression, int precision)
    {
        try
        {
            return expression.EvaluableNumerical ? NumericEvaluator.EvaluateAt(expression, precision).ImaginaryPart : null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }
}