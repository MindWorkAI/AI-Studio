using System.Globalization;

using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// The functions of the unknowns in a system, such as sin(x), each of which gets an unknown of its own.
/// </summary>
/// <remarks>
/// So sin(x) + cos(y) = 1 and sin(x) - cos(y) = 0 become a + b = 1 and a - b = 0, which PolynomialSystemSolver solves. Then, FunctionSystemSolver
/// looks for the unknowns with sin(x) = 1/2 and cos(y) = 1/2.<br/><br/>
/// Powers with the same base share an unknown where they can: 2^x and 2^(x + 2) become a and 4 * a, and e^(-3 * x) becomes a^(-3) with a = e^x.<br/><br/>
/// For a root such as a = sqrt(x), the system also says a^2 = x, which any solution fulfills. That often leaves nothing but a few numbers to try.<br/><br/>
/// Whether something is a polynomial shows from how it is written, before anything cancels: ln(x) - ln(x) + x = 0 has a function, since 0 solves
/// only what is left of it.
/// </remarks>
public sealed class SystemFunctions
{
    private const string LETTERS = "fgh";

    /// <summary>
    /// The largest multiple k for which b^(k * x) becomes a power of b^x.
    /// </summary>
    private const int MAX_MULTIPLE = 20;

    /// <summary>
    /// The largest n for which the system says a^n = x for the n-th root a.
    /// </summary>
    private const int MAX_ROOT = 6;

    private readonly HashSet<Entity.Variable> unknowns;

    private readonly List<Entity> all = [];

    private readonly Dictionary<Entity, Entity.Variable> variables = [];

    private readonly HashSet<string> usedNames;

    /// <summary>
    /// What the roots say, such as a^2 = x.
    /// </summary>
    private readonly List<Entity.Equalsf> rootEquations = [];

    /// <summary>
    /// Finds the functions of a system.
    /// </summary>
    /// <param name="system">The system.</param>
    public SystemFunctions(EquationSystem system)
    {
        this.System = system;
        this.unknowns = [..system.Unknowns];
        this.usedNames = [..MathVariables.FreeIn(system.Statement).Select(variable => variable.Name)];
        Entity.Equalsf[] equations = [..system.Equations.Select(equation => new Entity.Equalsf(this.Replace(equation.Left), this.Replace(equation.Right)))];
        this.Polynomials = this.all.Count == 0 ? system : new([..equations, ..this.rootEquations], [..system.Unknowns, ..this.all.Select(function => this.variables[function])]);
    }

    /// <summary>
    /// The system as it was read.
    /// </summary>
    public EquationSystem System { get; }

    /// <summary>
    /// The system with the unknowns for the functions, which come after its own. Its sides are polynomials of all of them, or fractions of these.
    /// </summary>
    public EquationSystem Polynomials { get; }

    /// <summary>
    /// The functions, in the order of the unknowns which stand for them.
    /// </summary>
    public IReadOnlyList<Entity> All => this.all;

    /// <summary>
    /// Whether an unknown occurs in a function.
    /// </summary>
    /// <param name="unknown">The position of the unknown.</param>
    /// <returns>True, when it does.</returns>
    public bool Contain(int unknown) => unknown < this.System.Unknowns.Count && this.all.Any(function => function.ContainsNode(this.System.Unknowns[unknown]));

    /// <summary>
    /// A variable which the system does not use.
    /// </summary>
    /// <returns>The variable, another one each time.</returns>
    public Entity.Variable NewVariable()
    {
        for (var number = 1;; number++)
            foreach (var letter in LETTERS)
                if (string.Create(CultureInfo.InvariantCulture, $"{letter}_{number}") is var name && this.usedNames.Add(name))
                    return MathS.Var(name);
    }

    private Entity Replace(Entity expression)
    {
        if (!this.HasUnknown(expression))
            return expression;

        return expression switch
        {
            Entity.Variable => expression,
            Entity.Sumf(var first, var second) => new Entity.Sumf(this.Replace(first), this.Replace(second)),
            Entity.Minusf(var minuend, var subtrahend) => new Entity.Minusf(this.Replace(minuend), this.Replace(subtrahend)),
            Entity.Mulf(var first, var second) => new Entity.Mulf(this.Replace(first), this.Replace(second)),
            Entity.Divf(var dividend, var divisor) => new Entity.Divf(this.Replace(dividend), this.Replace(divisor)),
            Entity.Powf(var powerBase, var exponent) when IsZero(exponent) => new Entity.Powf(this.Replace(powerBase), 0),
            Entity.Powf(var powerBase, Entity.Number.Integer exponent) => new Entity.Powf(this.Replace(powerBase), exponent),
            Entity.Powf(var radicand, var exponent) when RootExponentOf(exponent) is { } root => this.RootOf(radicand, root),
            Entity.Powf(var powerBase, var exponent) when !this.HasUnknown(powerBase) => this.PowerOf(powerBase, exponent),
            _ => this.VariableFor(expression),
        };
    }

    /// <summary>
    /// Whether an exponent is 0, such as 1 - 1. The power is then no function: it is 1 wherever its base is not 0, and has no value elsewhere, which ExactReader remembers.
    /// </summary>
    private static bool IsZero(Entity exponent) => NumericEvaluator.IsExactArithmetic(exponent) && NumericEvaluator.ExactValueOf(exponent) is Entity.Number.Integer { EInteger.IsZero: true };

    /// <summary>
    /// The exponent of a root or of its power, such as 1/3 or 2/3, which the reader may leave as a fraction of two numbers.
    /// </summary>
    /// <returns>The exponent in lowest terms, or null when the power is no root, or one of too high a degree.</returns>
    private static ERational? RootExponentOf(Entity exponent)
    {
        var value = exponent switch
        {
            Entity.Number.Rational number => number.ERational,
            Entity.Divf(Entity.Number.Integer dividend, Entity.Number.Integer divisor) when !divisor.EInteger.IsZero && divisor.EInteger.Abs().CompareTo(MAX_ROOT) <= 0 => ERational.Create(dividend.EInteger, divisor.EInteger),
            _ => ERational.One,
        };

        if (value.Denominator.CompareTo(MAX_ROOT) > 0)
            return null;

        var reduced = value.ToLowestTerms();
        return reduced.Denominator.Equals(EInteger.One) ? null : reduced;
    }

    /// <summary>
    /// Replaces a root, such as x^(1/3), or a power of it, such as x^(2/3).
    /// </summary>
    private Entity RootOf(Entity radicand, ERational exponent)
    {
        var root = new Entity.Powf(radicand, Entity.Number.Rational.Create(EInteger.One, exponent.Denominator));
        if (!this.variables.TryGetValue(root, out var variable))
        {
            var replacedRadicand = this.Replace(radicand);
            variable = this.VariableFor(root);
            this.rootEquations.Add(new(new Entity.Powf(variable, exponent.Denominator), replacedRadicand));
        }

        return exponent.Numerator.Equals(EInteger.One) ? variable : new Entity.Powf(variable, exponent.Numerator);
    }

    /// <summary>
    /// Replaces a power whose base has no unknown.
    /// </summary>
    private Entity PowerOf(Entity powerBase, Entity exponent) => exponent switch
    {
        _ when !this.HasUnknown(exponent) => new Entity.Powf(powerBase, exponent),
        Entity.Sumf(var first, var second) when !this.HasUnknown(first) || !this.HasUnknown(second) => new Entity.Mulf(this.PowerOf(powerBase, first), this.PowerOf(powerBase, second)),
        Entity.Minusf(var minuend, var subtrahend) when !this.HasUnknown(minuend) || !this.HasUnknown(subtrahend) => new Entity.Divf(this.PowerOf(powerBase, minuend), this.PowerOf(powerBase, subtrahend)),
        Entity.Mulf(Entity.Number.Integer multiple, var rest) when IsSmall(multiple) => new Entity.Powf(this.PowerOf(powerBase, rest), multiple),
        Entity.Mulf(var rest, Entity.Number.Integer multiple) when IsSmall(multiple) => new Entity.Powf(this.PowerOf(powerBase, rest), multiple),
        _ => this.VariableFor(new Entity.Powf(powerBase, exponent)),
    };

    private static bool IsSmall(Entity.Number.Integer multiple) => !multiple.EInteger.IsZero && multiple.EInteger.Abs().CompareTo(MAX_MULTIPLE) <= 0;

    private bool HasUnknown(Entity expression) => expression.FreeVariables.Any(this.unknowns.Contains);

    private Entity.Variable VariableFor(Entity function)
    {
        if (this.variables.TryGetValue(function, out var variable))
            return variable;

        this.all.Add(function);
        return this.variables[function] = this.NewVariable();
    }
}