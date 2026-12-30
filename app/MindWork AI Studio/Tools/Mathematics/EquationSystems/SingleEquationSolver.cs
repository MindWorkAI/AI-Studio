using AngouriMath;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// Solves a single equation as a system with one equation, where AngouriMath is not reliable or finds no closed form.
/// </summary>
/// <remarks>
/// AngouriMath is not reliable once the unknown occurs in functions, see AngouriMathBehaviorTests: for sin(1/x) = 0, it loses every second solution without a word,
/// and it says that tan(1/x) = 0 has none. Polynomials and their quotients are safe there, but most polynomials of degree 5 or more have no formula for their roots.
/// Their roots get decimals here.<br/><br/>
/// Make one for each call of a tool, and call it inside a computation of MathComputationService.
/// </remarks>
public sealed class SingleEquationSolver
{
    /// <summary>
    /// About how many characters the decimals of a root take, with those of its imaginary part.
    /// </summary>
    private const int CHARACTERS_OF_ROOT = 40;

    /// <summary>
    /// How many powers of a single base an equation with fractions may have until this solver comes before AngouriMath.
    /// </summary>
    /// <remarks>
    /// On a Mac, AngouriMath takes 4 seconds for the five powers in 50/(1 + x) + 50/(1 + x)^2 + ... + 1050/(1 + x)^5 = 950, the equation for the yield of a
    /// bond, and more than 20 seconds for sixty of them, only to find no closed form. This solver takes about one second. With a few powers of the same base,
    /// AngouriMath is fast, and finds a form which the polynomial does not show, such as 2^(1/10) - 1 for 1000/(1 + x)^10 = 500. It replaces the power by a
    /// variable, whose polynomial has a formula up to degree 4.
    /// </remarks>
    private const int MAX_POWERS = 4;

    private readonly EquationSystem system;

    private readonly ILogger logger;

    private readonly CancellationToken token;

    private SingleEquationSolver(EquationSystem system, ILogger logger, CancellationToken token)
    {
        this.system = system;
        this.logger = logger;
        this.token = token;
        this.HasFunctions = new SystemFunctions(system).All.Count > 0;
    }

    /// <summary>
    /// Whether the unknown occurs in functions.
    /// </summary>
    public bool HasFunctions { get; }

    /// <summary>
    /// Whether the unknown occurs in fractions which hardly ever have a closed form other than the one of their polynomial.
    /// </summary>
    private bool HasDifficultFractions
    {
        get
        {
            if (!this.system.Sides.SelectMany(side => side.Nodes).Any(this.IsFractionOfUnknown))
                return false;

            Entity[] powers = [..this.system.Sides.SelectMany(this.PowersOfUnknown).Distinct()];
            return powers.Length > MAX_POWERS || powers.Select(power => power is Entity.Powf(var powerBase, Entity.Number.Integer) ? powerBase : power).Distinct().Count() > 1;
        }
    }

    /// <summary>
    /// The solver for an equation.
    /// </summary>
    /// <param name="equation">The equation.</param>
    /// <param name="unknown">The variable to solve for.</param>
    /// <param name="logger">Hears about proofs which contradict the values of the expressions.</param>
    /// <param name="token">The cancellation token of the computation.</param>
    /// <returns>The solver, or null for an equation without the unknown, or with something no system of equations may have, such as a sum over a range.</returns>
    public static SingleEquationSolver? For(Entity.Equalsf equation, Entity.Variable unknown, ILogger logger, CancellationToken token)
    {
        const string NAME = "expression";
        if (!MathVariables.FreeIn(equation).Contains(unknown))
            return null;

        try
        {
            return new(new([new(EntryReader.CheckSide(equation.Left, NAME), EntryReader.CheckSide(equation.Right, NAME))], [unknown]), logger, token);
        }
        catch (MathComputationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Solves an equation which AngouriMath is not reliable for, or takes too long for.
    /// </summary>
    /// <param name="issues">The issues of the result. They stay as they are when there is none.</param>
    /// <returns>All solutions, or null when AngouriMath has to look for them.</returns>
    public SystemSolutions? SolveFirst(List<string> issues)
    {
        if (this.HasFunctions)
            return this.Solve(issues);

        var found = new List<string>();
        if (!this.HasDifficultFractions || this.Solve(found) is not { } solutions || solutions.Solutions.All(HasClosedForm))
            return null;

        issues.AddRange(found);
        return solutions;
    }

    /// <summary>
    /// Solves the equation.
    /// </summary>
    /// <param name="issues">The issues of the result. They stay as they are when there is none.</param>
    /// <returns>All solutions, or null when the solver cannot tell whether there are others. Without functions, some of them can be the roots of a polynomial, always with their decimals. With functions, each one has its value written out.</returns>
    public SystemSolutions? Solve(List<string> issues)
    {
        var found = new List<string>();
        try
        {
            var solutions = new EquationSystemSolver(this.system, found, this.logger, this.token).Solve();
            if (!solutions.IsComplete || solutions.Verification is SymbolicVerification.FAILED || !this.IsAnswer(solutions.Solutions))
                return null;

            issues.AddRange(found);
            return solutions;
        }
        catch (MathComputationException)
        {
            // The equation is too large, or nothing decides whether a value is 0:
            return null;
        }
    }

    private bool IsFractionOfUnknown(Entity node) => node switch
    {
        Entity.Divf(_, var denominator) => this.HasUnknown(denominator),
        Entity.Powf(var powerBase, Entity.Number.Real { EDecimal.IsNegative: true }) => this.HasUnknown(powerBase),
        _ => false,
    };

    /// <summary>
    /// The parts with the unknown which an expression adds, multiplies, and divides, such as x and (1 + x)^5 in 2*x + 3/(1 + x)^5.
    /// </summary>
    private IEnumerable<Entity> PowersOfUnknown(Entity expression) => expression switch
    {
        _ when !this.HasUnknown(expression) => [],
        Entity.Sumf(var first, var second) => this.PowersOfUnknown(first).Concat(this.PowersOfUnknown(second)),
        Entity.Minusf(var minuend, var subtrahend) => this.PowersOfUnknown(minuend).Concat(this.PowersOfUnknown(subtrahend)),
        Entity.Mulf(var first, var second) => this.PowersOfUnknown(first).Concat(this.PowersOfUnknown(second)),
        Entity.Divf(var dividend, var divisor) => this.HasUnknown(divisor) ? this.PowersOfUnknown(dividend).Append(divisor) : this.PowersOfUnknown(dividend),
        _ => [expression],
    };

    private bool HasUnknown(Entity expression) => expression.FreeVariables.Any(this.system.Unknowns.Contains);

    /// <summary>
    /// Whether AngouriMath can write a solution out. It decides this within milliseconds for the polynomial, but not for the equation it comes from.
    /// </summary>
    private static bool HasClosedForm(SystemSolution solution) => solution.Roots is not { } roots || !MathSolutions.HasUnsolvedPart(new Entity.Equalsf(roots.Polynomial, 0).Solve(roots.Unknown));

    /// <summary>
    /// Whether the solutions say enough, and are short enough for an answer. The LaTeX of a solution can have twice as many characters as its text.
    /// </summary>
    private bool IsAnswer(IReadOnlyList<SystemSolution> solutions) => this.HasFunctions
        ? solutions.All(solution => solution.Roots is null)
        : solutions.All(solution => solution.Roots is not { Numbers.Count: 0 })
          && solutions.Sum(solution => (long)(solution.Roots?.Polynomial ?? solution.Values[0]).Stringize().Length + CHARACTERS_OF_ROOT * (solution.Roots?.Numbers.Count ?? 0)) <= MathLimits.MAX_RESULT_LENGTH / 2;
}