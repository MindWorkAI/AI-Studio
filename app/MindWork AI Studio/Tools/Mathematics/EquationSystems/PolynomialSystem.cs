using System.Globalization;

using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// A system of equations whose sides are polynomials of the unknowns.
/// </summary>
/// <remarks>
/// The coefficients may be anything ExactReader reads, also formulas with the given variables, such as sin(a). Whether an equation
/// is a polynomial shows from how it is written, before anything cancels: ln(x) - ln(x) + x = 0 is none, since 0 solves
/// only what is left of it.
/// </remarks>
public sealed class PolynomialSystem
{
    private readonly ExactArithmetic arithmetic;

    private readonly EquationSystem system;

    private readonly int[] unknowns;

    private readonly ExactFraction[] differences;

    private readonly IReadOnlyDictionary<ExactMonomial, ExactPolynomial>[] coefficients;

    private PolynomialSystem(ExactArithmetic arithmetic, EquationSystem system)
    {
        this.arithmetic = arithmetic;
        this.system = system;

        // As the first unknowns of the ring, they lead every polynomial:
        this.unknowns = [..system.Unknowns.Select(unknown => arithmetic.Ring.UnknownFor(unknown).Unknowns.Single())];
        this.differences = [..system.Equations.Select(equation => arithmetic.Fractions.Subtract(arithmetic.Reader.Read(equation.Left), arithmetic.Reader.Read(equation.Right)))];
        this.coefficients = [..this.differences.Select(difference => this.CoefficientsOf(difference.Numerator))];
    }

    /// <summary>
    /// Reads a system of equations as one of polynomials.
    /// </summary>
    /// <param name="arithmetic">The arithmetic of the call, which has read nothing yet.</param>
    /// <param name="system">The system.</param>
    /// <returns>The polynomials, or null when an unknown occurs in anything else, such as sin(x) or 1/x.</returns>
    /// <exception cref="MathComputationException">The exact numbers get too long, or a divisor is 0.</exception>
    public static PolynomialSystem? Read(ExactArithmetic arithmetic, EquationSystem system)
    {
        HashSet<Entity.Variable> unknowns = [..system.Unknowns];
        return system.Sides.All(side => IsPolynomial(side, unknowns)) ? new(arithmetic, system) : null;
    }

    /// <summary>
    /// Whether no unknown is multiplied by an unknown.
    /// </summary>
    public bool IsLinear => this.coefficients.All(equation => equation.Keys.All(monomial => monomial.Degree <= 1));

    /// <summary>
    /// How large the system is, as a refusal says it.
    /// </summary>
    public string Size => string.Create(CultureInfo.InvariantCulture, $"The system has {this.system.Equations.Count} equations and {this.unknowns.Length} unknowns");

    /// <summary>
    /// The coefficients of a linear system, one row for each equation and one column for each unknown.
    /// </summary>
    public ExactMatrix LinearCoefficients => ExactMatrix.Of(this.coefficients.Length, this.unknowns.Length, (equation, unknown) => this.CoefficientAt(equation, ExactMonomial.PowerOf(this.unknowns[unknown])));

    /// <summary>
    /// The constants of a linear system on the right side of its equations, one row for each.
    /// </summary>
    public ExactMatrix Constants => ExactMatrix.Of(this.coefficients.Length, 1, (equation, _) => this.arithmetic.Fractions.Subtract(ExactFraction.ZERO, this.CoefficientAt(equation, ExactMonomial.ONE)));

    /// <summary>
    /// The difference of both sides of an equation as this system reads it, written out for the check.
    /// </summary>
    /// <param name="equation">The equation, counted from 0.</param>
    /// <returns>The expression, a sum of products with the unknowns.</returns>
    public Entity DifferenceOf(int equation) => this.arithmetic.Writer.Write(this.differences[equation]);

    private ExactFraction CoefficientAt(int equation, ExactMonomial monomial) => this.coefficients[equation].TryGetValue(monomial, out var coefficient) ? ExactFraction.Of(coefficient) : ExactFraction.ZERO;

    private Dictionary<ExactMonomial, ExactPolynomial> CoefficientsOf(ExactPolynomial value) => value.Terms
        .GroupBy(term => term.Key.Monomial.Only(this.IsUnknown))
        .ToDictionary(group => group.Key, group => new ExactPolynomial(group.ToDictionary(term => term.Key with { Monomial = term.Key.Monomial.Only(unknown => !this.IsUnknown(unknown)) }, term => term.Value)));

    private bool IsUnknown(int unknown) => unknown < this.unknowns.Length;

    private static bool IsPolynomial(Entity expression, HashSet<Entity.Variable> unknowns)
    {
        if (!HasUnknowns(expression, unknowns))
            return true;

        return expression switch
        {
            Entity.Variable => true,
            Entity.Sumf or Entity.Minusf or Entity.Mulf => expression.DirectChildren.All(child => IsPolynomial(child, unknowns)),
            Entity.Divf(var dividend, var divisor) => IsPolynomial(dividend, unknowns) && !HasUnknowns(divisor, unknowns),
            Entity.Powf(var powerBase, Entity.Number.Integer exponent) => exponent.EInteger.Sign > 0 && IsPolynomial(powerBase, unknowns),
            _ => false,
        };
    }

    private static bool HasUnknowns(Entity expression, HashSet<Entity.Variable> unknowns) => expression.FreeVariables.Any(unknowns.Contains);
}