using AngouriMath;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// Solves a single equation whose unknown occurs in functions, such as sin(1/x) = 0, as a system with one equation.
/// </summary>
/// <remarks>
/// AngouriMath solves such equations as well, but not reliably, see AngouriMathBehaviorTests: for sin(1/x) = 0, it loses every second solution without a word,
/// and it says that tan(1/x) = 0 has none. Polynomials and their quotients are safe there.<br/><br/>
/// Make one for each call of a tool, and call it inside a computation of MathComputationService.
/// </remarks>
public sealed class FunctionEquationSolver
{
    private readonly EquationSystem system;

    private readonly ILogger logger;

    private readonly CancellationToken token;

    private FunctionEquationSolver(EquationSystem system, ILogger logger, CancellationToken token)
    {
        this.system = system;
        this.logger = logger;
        this.token = token;
    }

    /// <summary>
    /// The solver for an equation.
    /// </summary>
    /// <param name="equation">The equation.</param>
    /// <param name="unknown">The variable to solve for.</param>
    /// <param name="logger">Hears about proofs which contradict the values of the expressions.</param>
    /// <param name="token">The cancellation token of the computation.</param>
    /// <returns>The solver, or null for an equation without functions of the unknown, or with something no system of equations may have, such as a sum over a range.</returns>
    public static FunctionEquationSolver? For(Entity.Equalsf equation, Entity.Variable unknown, ILogger logger, CancellationToken token)
    {
        const string NAME = "expression";
        if (!MathVariables.FreeIn(equation).Contains(unknown))
            return null;

        try
        {
            var system = new EquationSystem([new(EntryReader.CheckSide(equation.Left, NAME), EntryReader.CheckSide(equation.Right, NAME))], [unknown]);
            return new SystemFunctions(system).All.Count > 0 ? new(system, logger, token) : null;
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
    /// <returns>All solutions, each with its value written out, or null when the solver finds others or cannot tell whether there are any.</returns>
    public SystemSolutions? Solve(List<string> issues)
    {
        var found = new List<string>();
        try
        {
            var solutions = new EquationSystemSolver(this.system, found, this.logger, this.token).Solve();
            if (!solutions.IsComplete || solutions.Verification is SymbolicVerification.FAILED || solutions.Solutions.Any(solution => solution.Roots is not null))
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
}