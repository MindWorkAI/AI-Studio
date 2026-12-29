using System.Numerics;

using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// Leaves out whole periods, such as 2 * pi * n in sin(x + 2 * pi * n), where n is the index of a family of solutions.
/// </summary>
/// <remarks>
/// So a family which solves one equation has a single value in the next one, which then holds for all of its members or for none.<br/><br/>
/// Call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="arithmetic">The arithmetic of the call.</param>
public sealed class IndexPeriods(ExactArithmetic arithmetic)
{
    /// <summary>
    /// The most classes into which a family is split.
    /// </summary>
    private const int MAX_CLASSES = 12;

    /// <summary>
    /// The largest exponent for which e^(3 * ln(2)) becomes 2^3.
    /// </summary>
    private const int MAX_EXPONENT = 20;

    /// <summary>
    /// Leaves out the whole periods of all functions in an expression.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <param name="indices">The indices of the family.</param>
    /// <returns>An expression with the same value for all values of the indices.</returns>
    /// <exception cref="MathComputationException">The argument of a function divides by 0, or takes too much work.</exception>
    public Entity LeaveOut(Entity expression, IReadOnlyList<SolutionIndex> indices)
    {
        var integers = IntegersOf(indices);
        return HasAny(expression, integers) ? expression.Replace(node => ArgumentOf(node, integers) is { } argument ? this.LeaveOut(node, argument, integers) : node) : expression;
    }

    /// <summary>
    /// The classes of an index for each of which all functions in an expression have a single value.
    /// </summary>
    /// <param name="expression">The expression, from which LeaveOut left out the whole periods.</param>
    /// <param name="indices">The indices of the family.</param>
    /// <returns>The classes of the first index which has any, or null when there are none, or too many.</returns>
    /// <exception cref="MathComputationException">The argument of a function divides by 0, or takes too much work.</exception>
    public IndexClasses? ClassesOf(Entity expression, IReadOnlyList<SolutionIndex> indices)
    {
        var integers = IntegersOf(indices);
        PeriodicArgument[] arguments = [..expression.Nodes.Select(node => ArgumentOf(node, integers)).OfType<PeriodicArgument>().Distinct()];
        foreach (var integer in integers)
        {
            var count = BigInteger.One;
            foreach (var argument in arguments)
            {
                if (this.MultipleOf(arithmetic.Reader.Read(argument.Argument), integer, argument.Roots) is not { Numerator.Integer: { } numerator, Denominator.Integer: { } denominator })
                    continue;

                // With 2/3 * pi * n, every third n adds a whole period:
                var period = argument.Period * denominator;
                var classes = period / BigInteger.GreatestCommonDivisor(numerator, period);
                count = count / BigInteger.GreatestCommonDivisor(count, classes) * classes;
            }

            if (count > BigInteger.One && count <= MAX_CLASSES)
                return new(integer, (int)count);
        }

        return null;
    }

    private Entity LeaveOut(Entity function, PeriodicArgument argument, IReadOnlyList<Entity.Variable> integers)
    {
        var value = arithmetic.Reader.Read(argument.Argument);
        var rest = integers.Aggregate(value, (remaining, integer) => this.MultipleOf(remaining, integer, argument.Roots) is { Denominator.IsOne: true, Numerator.Integer: { } multiple } && multiple % argument.Period == 0
            ? arithmetic.Fractions.Of(remaining.Numerator.CoefficientsOf(this.PositionOf(integer))[0], remaining.Denominator)
            : remaining);

        if (rest.Equals(value))
            return function;

        var written = arithmetic.Writer.Write(rest);
        return function switch
        {
            Entity.Sinf => new Entity.Sinf(written),
            Entity.Cosf => new Entity.Cosf(written),
            Entity.Tanf => new Entity.Tanf(written),
            Entity.Cotanf => new Entity.Cotanf(written),
            Entity.Powf(var powerBase, _) => this.PowerOfLogarithm(written) ?? new Entity.Powf(powerBase, IsNatural(powerBase) ? written : arithmetic.Writer.Write(arithmetic.Fractions.Divide(rest, arithmetic.Reader.Read(MathS.Ln(powerBase))))),
            _ => function,
        };
    }

    /// <summary>
    /// The value of e^(k * ln(a)) for an integer k, which is a^k.
    /// </summary>
    private Entity? PowerOfLogarithm(Entity exponent)
    {
        if (exponent.Nodes.OfType<Entity.Logf>().Where(candidate => IsNatural(candidate.Base)).Distinct().ToList() is not [var logarithm] || arithmetic.Reader.MultipleOf(logarithm, 0, exponent) is not { Denominator.IsOne: true, Numerator.Integer: { } power } || BigInteger.Abs(power) > MAX_EXPONENT)
            return null;

        return power.IsOne ? logarithm.Antilogarithm : new Entity.Powf(logarithm.Antilogarithm, (int)power);
    }

    /// <summary>
    /// How many times pi, or i * pi, an argument grows with each step of an index.
    /// </summary>
    /// <returns>The rational multiple, or null when it grows in another way.</returns>
    private ExactFraction? MultipleOf(ExactFraction argument, Entity.Variable integer, ulong roots) => argument.Numerator.CoefficientsOf(this.PositionOf(integer)) is [_, var coefficient]
        ? arithmetic.Reader.MultipleOf(MathS.pi, roots, arithmetic.Writer.Write(arithmetic.Fractions.Of(coefficient, argument.Denominator)))
        : null;

    private int PositionOf(Entity.Variable variable) => arithmetic.Ring.UnknownFor(variable).Unknowns.Single();

    private static PeriodicArgument? ArgumentOf(Entity function, IReadOnlyList<Entity.Variable> integers) => function switch
    {
        Entity.Sinf(var angle) when HasAny(angle, integers) => new(angle, 2, 0),
        Entity.Cosf(var angle) when HasAny(angle, integers) => new(angle, 2, 0),
        Entity.Tanf(var angle) when HasAny(angle, integers) => new(angle, 1, 0),
        Entity.Cotanf(var angle) when HasAny(angle, integers) => new(angle, 1, 0),
        Entity.Powf(var powerBase, var exponent) when HasAny(exponent, integers) && !HasAny(powerBase, integers) => new(IsNatural(powerBase) ? exponent : exponent * MathS.Ln(powerBase), 2, ExactTerm.IMAGINARY_UNIT),
        _ => null,
    };

    private static bool IsNatural(Entity powerBase) => powerBase is Entity.Constant { Name: "e" };

    private static bool HasAny(Entity expression, IReadOnlyList<Entity.Variable> integers) => integers.Count > 0 && expression.FreeVariables.Any(integers.Contains);

    private static IReadOnlyList<Entity.Variable> IntegersOf(IReadOnlyList<SolutionIndex> indices) => [..indices.Where(index => index.Over is Entity.Set.SpecialSet.Integers).Select(index => index.Variable)];
}