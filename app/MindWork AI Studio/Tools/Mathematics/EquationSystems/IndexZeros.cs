using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// Tells for which members of a family of solutions a value is 0, such as n = 0 for 2 * pi * n, and no integer n for 2 * pi * n + pi.
/// </summary>
/// <remarks>
/// Call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="arithmetic">The arithmetic of the call.</param>
public sealed class IndexZeros(ExactArithmetic arithmetic)
{
    /// <summary>
    /// The precision which tells whether a number is an integer.
    /// </summary>
    private const int DIGITS = 50;

    /// <summary>
    /// How far a number has to be from any integer to be surely none.
    /// </summary>
    private static readonly EDecimal MIN_DISTANCE = EDecimal.FromString("1e-30");

    /// <summary>
    /// Whether a value is 0 for no member of a family.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="indices">The indices of the family.</param>
    /// <returns>True only when that is certain.</returns>
    public bool IsNeverZero(ExactPolynomial value, IReadOnlyList<SolutionIndex> indices)
    {
        if (this.ZeroOf(value, indices) is not { Value: var zero } || arithmetic.DependsOnVariables(zero.Numerator) || arithmetic.DependsOnVariables(zero.Denominator))
            return false;

        var number = NumericEvaluator.EvaluateAt(arithmetic.Writer.Write(zero), DIGITS);
        var real = number.RealPart.EDecimal;
        return number.ImaginaryPart.EDecimal.Abs().CompareTo(MIN_DISTANCE) > 0 || real.Subtract(real.RoundToExponent(EInteger.Zero)).Abs().CompareTo(MIN_DISTANCE) > 0;
    }

    /// <summary>
    /// What is left of one value where another one is 0, such as 1 of 1 - 2 * pi * n where 2 * pi * n is 0.
    /// </summary>
    /// <param name="value">The value which is 0.</param>
    /// <param name="other">The other value.</param>
    /// <param name="indices">The indices of the family.</param>
    /// <returns>A polynomial which is 0 whenever both are. It is the other value itself when nothing tells where the first one is 0.</returns>
    public ExactPolynomial ValueWhereZero(ExactPolynomial value, ExactPolynomial other, IReadOnlyList<SolutionIndex> indices) => this.ZeroOf(value, indices) is { } zero
        ? new ExactSubstitution(arithmetic, zero.Position, zero.Value).Into(other).Numerator
        : other;

    /// <summary>
    /// What an index has to be to make a value 0.
    /// </summary>
    /// <returns>The first index which occurs in nothing but a multiple of itself, or null when there is none.</returns>
    private IndexZero? ZeroOf(ExactPolynomial value, IReadOnlyList<SolutionIndex> indices)
    {
        foreach (var index in indices.Where(index => index.Over is Entity.Set.SpecialSet.Integers))
        {
            var position = arithmetic.Ring.UnknownFor(index.Variable).Unknowns.Single();
            if (value.CoefficientsOf(position) is not [var constant, var factor] || arithmetic.DependsOnVariables(factor) || this.IsInFunctionOf(value, index.Variable) || arithmetic.ZeroTest.IsZero(factor))
                continue;

            return new(position, arithmetic.Cancellation.Cancel(arithmetic.Fractions.Of(constant.Negated(), factor)));
        }

        return null;
    }

    private bool IsInFunctionOf(ExactPolynomial value, Entity.Variable index) => value.Unknowns.Select(position => arithmetic.Ring.Unknowns[position]).Any(unknown => unknown.Kind is ExactUnknownKind.FUNCTION && unknown.Expression.ContainsNode(index));
}