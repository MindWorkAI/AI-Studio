using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Proves that expressions with square roots, or with i, are 0.
/// </summary>
/// <remarks>
/// IdentityProver sees sqrt(33) as a value nobody knows anything about. So a variable u takes the place of the root. An expression
/// in which the root is squared at most is then 0 for u = sqrt(33) when it is a multiple of u^2 - 33, and the other factor is what u^2
/// is multiplied by. That is an identity of polynomials.<br/><br/>
/// Call it inside a computation of MathComputationService.
/// </remarks>
public static class RootIdentity
{
    /// <summary>
    /// The most roots an expression may have, i among them. Each of them makes the identity about four times as long.
    /// </summary>
    private const int MAX_ROOTS = 2;

    private static readonly Entity ZERO = Entity.Number.Integer.Zero;

    private static readonly Entity ONE = Entity.Number.Integer.One;

    private static readonly Entity.Number.Rational HALF = (Entity.Number.Rational)(ONE / 2).InnerSimplified;

    /// <summary>
    /// Tries to prove that an expression is 0.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <returns>True when it is. False says nothing: there can be no root in the expression, or too many of them, or one inside of another.</returns>
    public static bool IsProvedZero(Entity expression)
    {
        Entity.Powf[] roots = [..expression.Nodes.OfType<Entity.Powf>().Where(IsSquareRoot).Distinct()];
        var hasImaginary = expression.Nodes.Any(IsImaginary);
        if (roots.Length + (hasImaginary ? 1 : 0) is 0 or > MAX_ROOTS || roots.Any(root => root.Base.Nodes.Any(node => IsImaginary(node) || node is Entity.Powf power && IsSquareRoot(power))))
            return false;

        HashSet<string> used = [..MathVariables.FreeIn(expression).Select(variable => variable.Name)];
        Entity.Variable[] names = [..Enumerable.Range(1, used.Count + MAX_ROOTS).Select(number => $"u_{number}").Where(name => !used.Contains(name)).Take(MAX_ROOTS).Select(MathS.Var)];
        var imaginary = names[^1];
        var rest = expression.Replace(node => node switch
        {
            Entity.Powf power when IsSquareRoot(power) => names[Array.IndexOf(roots, power)],
            Entity.Number.Complex number when IsImaginary(number) => number.RealPart + number.ImaginaryPart * imaginary,
            _ => node,
        });

        var written = rest;
        var multiples = ZERO;
        for (var index = 0; index < roots.Length; index++)
            Reduce(names[index], roots[index].Base);

        if (hasImaginary)
            Reduce(imaginary, -ONE);

        return RationalIdentity.Decide(written, multiples).Verdict is IdentityVerdict.PROVED;

        void Reduce(Entity.Variable root, Entity square)
        {
            var multiple = SquareFactorOf(rest, root) * (MathS.Sqr(root) - square);
            multiples += multiple;
            rest -= multiple;
        }
    }

    /// <summary>
    /// What the square of a variable is multiplied by, when there is no higher power of it.
    /// </summary>
    private static Entity SquareFactorOf(Entity expression, Entity.Variable variable) => (expression.Substitute(variable, ONE) + expression.Substitute(variable, -ONE)) / 2 - expression.Substitute(variable, ZERO);

    private static bool IsSquareRoot(Entity.Powf power) => HALF.Equals(power.Exponent.InnerSimplified);

    private static bool IsImaginary(Entity node) => node is Entity.Number.Complex and not Entity.Number.Real;
}