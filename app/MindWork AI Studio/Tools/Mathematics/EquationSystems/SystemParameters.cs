using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// The free parameters of the solutions, such as p_1 in x = 1 - p_1 and y = p_1 for x + y = 1.
/// </summary>
/// <remarks>
/// While the tool solves a system, each unknown has a parameter of its own, which counts as a given variable. The result numbers those
/// of each solution from 1.<br/><br/>
/// Make one for each call of a tool.
/// </remarks>
/// <param name="arithmetic">The arithmetic of the call.</param>
/// <param name="functions">The system with its functions, each of which counts as an unknown.</param>
public sealed class SystemParameters(ExactArithmetic arithmetic, SystemFunctions functions)
{
    private static readonly Entity HALF = Entity.Number.Rational.Create(1, 2);

    /// <summary>
    /// The unknown each parameter stands for, by the positions of both in the ring. Empty until the first one is needed.
    /// </summary>
    private readonly Dictionary<int, int> unknowns = [];

    private Entity.Variable[]? variables;

    /// <summary>
    /// The parameters for all unknowns. Only solutions which need one refuse a system which leaves no names for them.
    /// </summary>
    private Entity.Variable[] Variables => this.variables ??= LinearSystemAlgebra.ParametersFor(functions.Polynomials.Unknowns.Count, [..functions.System.Sides, ..functions.Polynomials.Unknowns]);

    /// <summary>
    /// The parameter which stands for any value of an unknown.
    /// </summary>
    /// <param name="unknown">The position of the unknown.</param>
    /// <returns>The parameter.</returns>
    public ExactFraction For(int unknown)
    {
        // The ring writes them in the order in which it gets to know them:
        if (this.unknowns.Count == 0)
            foreach (var (position, variable) in this.Variables.Index())
                this.unknowns[arithmetic.Ring.UnknownFor(variable).Unknowns.Single()] = position;

        return this.ParameterAt(unknown);
    }

    /// <summary>
    /// Whether a variable is one of the parameters.
    /// </summary>
    /// <param name="variable">The variable.</param>
    /// <returns>True, when it is.</returns>
    public bool Contain(Entity.Variable variable) => this.unknowns.Count > 0 && this.Variables.Contains(variable);

    /// <summary>
    /// Whether the value of a polynomial depends on a parameter.
    /// </summary>
    /// <param name="value">The polynomial.</param>
    /// <returns>True, when a parameter occurs in it, also inside a root.</returns>
    public bool AreIn(ExactPolynomial value) => this.unknowns.Count > 0 && value.Unknowns.Any(position => this.unknowns.ContainsKey(position) || this.IsFormula(position));

    /// <summary>
    /// Turns the parameters of a polynomial back into the unknowns.
    /// </summary>
    /// <remarks>
    /// A root of a parameter would leave no polynomial. But a + b * sqrt(c) is 0 only where a^2 - b^2 * c is, so this takes its place. It may
    /// be 0 elsewhere, too.
    /// </remarks>
    /// <param name="value">The polynomial.</param>
    /// <returns>A polynomial of the unknowns which is 0 wherever the value is, or null when there is another formula than a square root.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactPolynomial? PutBack(ExactPolynomial value)
    {
        var fractions = arithmetic.Fractions;
        while (value.Unknowns.Where(this.IsFormula).Select(position => (int?)position).FirstOrDefault() is { } root)
        {
            if (arithmetic.Ring.Unknowns[root].Expression is not Entity.Powf(var radicand, var exponent) || !exponent.Equals(HALF))
                return null;

            var square = arithmetic.Reader.Read(radicand);
            var coefficients = value.CoefficientsOf(root).Index().ToLookup(coefficient => coefficient.Index % 2 == 1, coefficient => fractions.Multiply(ExactFraction.Of(coefficient.Item), fractions.Power(square, coefficient.Index / 2)));
            var without = coefficients[false].Aggregate(ExactFraction.ZERO, fractions.Add);
            var with = coefficients[true].Aggregate(ExactFraction.ZERO, fractions.Add);
            value = fractions.Subtract(fractions.Multiply(without, without), fractions.Multiply(square, fractions.Multiply(with, with))).Numerator;
        }

        return this.unknowns.Aggregate(value, (rest, pair) => new ExactSubstitution(arithmetic, pair.Key, this.UnknownAt(pair.Value)).Into(rest).Numerator);
    }

    /// <summary>
    /// The unknowns which are free in a solution, i.e., whose value is their own parameter.
    /// </summary>
    /// <param name="values">The value of each unknown.</param>
    /// <returns>Their positions in the ring.</returns>
    public IReadOnlyList<int> FreeIn(IReadOnlyList<ExactFraction> values) => this.unknowns.Count == 0 ? [] : [..Enumerable.Range(0, values.Count).Where(unknown => values[unknown].Equals(this.ParameterAt(unknown)))];

    /// <summary>
    /// The value which a solution with free unknowns gives for the values another solution has for these.
    /// </summary>
    /// <param name="value">A value of the one solution.</param>
    /// <param name="free">Its free unknowns.</param>
    /// <param name="values">The values of the other solution.</param>
    /// <returns>The value, or null when there is none.</returns>
    public ExactFraction? ValueFor(ExactFraction value, IReadOnlyList<int> free, IReadOnlyList<ExactFraction> values)
    {
        var expression = free.Aggregate(arithmetic.Writer.Write(value), (rest, unknown) => rest.Substitute(this.Variables[unknown], arithmetic.Writer.Write(values[unknown])));
        try
        {
            return arithmetic.Reader.Read(expression);
        }
        catch (MathComputationException)
        {
            // The value divides by 0 there:
            return null;
        }
    }

    /// <summary>
    /// Gives the parameters of a solution the numbers from 1 on.
    /// </summary>
    /// <param name="expression">A part of the solution.</param>
    /// <param name="free">The free unknowns of the solution, in their order.</param>
    /// <returns>The same part with the names of the result.</returns>
    public Entity Number(Entity expression, IReadOnlyList<int> free)
    {
        // Each number is at most the one before, so none of them is in use any more when its turn comes:
        for (var index = 0; index < free.Count; index++)
            expression = expression.Substitute(this.Variables[free[index]], this.Variables[index]);

        return expression;
    }

    /// <summary>
    /// The names of the parameters in the result.
    /// </summary>
    /// <param name="count">How many the solution with the most of them has.</param>
    /// <returns>The names.</returns>
    public IReadOnlyList<string> NamesOf(int count) => count == 0 ? [] : [..this.Variables.Take(count).Select(variable => variable.Name)];

    /// <summary>
    /// Whether an unknown of the ring is a formula with a parameter, such as sqrt(1 - p_1^2).
    /// </summary>
    private bool IsFormula(int position) => arithmetic.Ring.Unknowns[position] is { Kind: ExactUnknownKind.FUNCTION } formula && this.unknowns.Values.Any(unknown => formula.Expression.ContainsNode(this.Variables[unknown]));

    private ExactFraction ParameterAt(int unknown) => ExactFraction.Of(arithmetic.Ring.UnknownFor(this.Variables[unknown]));

    private ExactFraction UnknownAt(int position) => ExactFraction.Of(arithmetic.Ring.UnknownFor(functions.Polynomials.Unknowns[position]));
}