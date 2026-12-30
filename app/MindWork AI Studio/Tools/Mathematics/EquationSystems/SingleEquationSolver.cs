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
    /// Whether the unknown occurs in functions, so that this solver has to come before AngouriMath.
    /// </summary>
    public bool HasFunctions { get; }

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

    /// <summary>
    /// Whether the solutions say enough, and are short enough for an answer. The LaTeX of a solution can have twice as many characters as its text.
    /// </summary>
    private bool IsAnswer(IReadOnlyList<SystemSolution> solutions) => this.HasFunctions
        ? solutions.All(solution => solution.Roots is null)
        : solutions.All(solution => solution.Roots is not { Numbers.Count: 0 })
          && solutions.Sum(solution => (long)(solution.Roots?.Polynomial ?? solution.Values[0]).Stringize().Length + CHARACTERS_OF_ROOT * (solution.Roots?.Numbers.Count ?? 0)) <= MathLimits.MAX_RESULT_LENGTH / 2;
}