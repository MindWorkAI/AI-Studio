using System.Globalization;

using AIStudio.Tools.Mathematics.ExactMatrices;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// A system of equations whose sides are polynomials of the unknowns, or fractions of them.
/// </summary>
/// <remarks>
/// The coefficients may be anything ExactReader reads, also formulas with the given variables, such as sin(a). A solution must not make
/// any of the divisors 0, even when they cancel: 1 does not solve (x^2 - 1)/(x - 1) = 2.<br/><br/>
/// The unknowns are the first ones of the ring, in their order, so the position of an unknown is the same in both.
/// </remarks>
public sealed class PolynomialSystem
{
    private readonly ExactArithmetic arithmetic;

    private readonly ExactFraction[] differences;

    private readonly IReadOnlyDictionary<ExactMonomial, ExactPolynomial>[] coefficients;

    private readonly SystemFunctions functions;

    /// <summary>
    /// Reads the equations.
    /// </summary>
    /// <param name="arithmetic">The arithmetic of the call, which has read nothing yet.</param>
    /// <param name="functions">The system with its functions.</param>
    /// <exception cref="MathComputationException">The exact numbers get too long, or a divisor is 0.</exception>
    public PolynomialSystem(ExactArithmetic arithmetic, SystemFunctions functions)
    {
        var system = functions.Polynomials;
        this.arithmetic = arithmetic;
        this.functions = functions;
        this.UnknownCount = system.Unknowns.Count;

        // As the first unknowns of the ring, they lead every polynomial:
        foreach (var unknown in system.Unknowns)
            arithmetic.Ring.UnknownFor(unknown);

        this.differences = [..system.Equations.Select(equation => arithmetic.Fractions.Subtract(arithmetic.Reader.Read(equation.Left), arithmetic.Reader.Read(equation.Right)))];
        this.coefficients = [..this.differences.Select(difference => difference.Numerator.CoefficientsBy(this.IsUnknown))];
        this.Divisors = [..arithmetic.Reader.Divisors.Where(this.HasUnknowns)];
        this.GivenDivisors = [..arithmetic.Reader.Divisors.Where(divisor => !this.HasUnknowns(divisor))];
    }

    /// <summary>
    /// The number of unknowns, including those for the functions, whose positions in the ring begin with 0.
    /// </summary>
    public int UnknownCount { get; }

    /// <summary>
    /// What has to be 0 in each equation, i.e., the numerator of the difference of its sides.
    /// </summary>
    public IReadOnlyList<ExactPolynomial> Equations => [..this.differences.Select(difference => difference.Numerator)];

    /// <summary>
    /// The difference of both sides of each equation.
    /// </summary>
    public IReadOnlyList<ExactFraction> Differences => this.differences;

    /// <summary>
    /// The divisors with unknowns, none of which a solution makes 0.
    /// </summary>
    public IReadOnlyList<ExactPolynomial> Divisors { get; }

    /// <summary>
    /// The divisors with given variables only, which must not be 0 for the system to say anything.
    /// </summary>
    public IReadOnlyList<ExactPolynomial> GivenDivisors { get; }

    /// <summary>
    /// Whether no unknown is multiplied by an unknown, below a fraction bar, or in a function.
    /// </summary>
    public bool IsLinear => this.functions.All.Count == 0 && this.Divisors.Count == 0 && this.coefficients.All(equation => equation.Keys.All(monomial => monomial.Degree <= 1));

    /// <summary>
    /// How large the system is, as a refusal says it.
    /// </summary>
    public string Size => string.Create(CultureInfo.InvariantCulture, $"The system has {this.differences.Length} equations and {this.UnknownCount} unknowns");

    /// <summary>
    /// The coefficients of a linear system, one row for each equation and one column for each unknown.
    /// </summary>
    public ExactMatrix LinearCoefficients => ExactMatrix.Of(this.coefficients.Length, this.UnknownCount, (equation, unknown) => this.CoefficientAt(equation, ExactMonomial.PowerOf(unknown)));

    /// <summary>
    /// The constants of a linear system on the right side of its equations, one row for each.
    /// </summary>
    public ExactMatrix Constants => ExactMatrix.Of(this.coefficients.Length, 1, (equation, _) => this.arithmetic.Fractions.Subtract(ExactFraction.ZERO, this.CoefficientAt(equation, ExactMonomial.ONE)));

    /// <summary>
    /// Whether a position in the ring is that of an unknown of the system.
    /// </summary>
    /// <param name="position">The position.</param>
    /// <returns>True, when it is.</returns>
    public bool IsUnknown(int position) => position < this.UnknownCount;

    /// <summary>
    /// Whether an unknown also occurs in a function, such as x in x^2 + y^2 = 1 and sin(x) = 0.
    /// </summary>
    /// <param name="position">The position of the unknown.</param>
    /// <returns>True, when it does.</returns>
    public bool IsInFunction(int position) => this.functions.Contain(position);

    /// <summary>
    /// Whether a polynomial has any of the unknowns.
    /// </summary>
    /// <param name="value">The polynomial.</param>
    /// <returns>True, when it does.</returns>
    public bool HasUnknowns(ExactPolynomial value) => value.Unknowns.Any(this.IsUnknown);

    /// <summary>
    /// Whether the value of a polynomial also depends on variables which are no unknowns.
    /// </summary>
    /// <param name="value">The polynomial.</param>
    /// <returns>True, when there is a given variable or a formula with one.</returns>
    public bool HasGivenVariables(ExactPolynomial value) => value.CoefficientsBy(this.IsUnknown).Values.Any(this.arithmetic.DependsOnVariables);

    /// <summary>
    /// The largest number of unknowns which are multiplied with each other in a term of a polynomial.
    /// </summary>
    /// <param name="value">The polynomial.</param>
    /// <returns>The degree, which is 0 without any unknowns.</returns>
    public int DegreeOf(ExactPolynomial value) => value.Terms.Keys.Select(term => term.Monomial.Only(this.IsUnknown).Degree).DefaultIfEmpty(0).Max();

    private ExactFraction CoefficientAt(int equation, ExactMonomial monomial) => this.coefficients[equation].TryGetValue(monomial, out var coefficient) ? ExactFraction.Of(coefficient) : ExactFraction.ZERO;
}