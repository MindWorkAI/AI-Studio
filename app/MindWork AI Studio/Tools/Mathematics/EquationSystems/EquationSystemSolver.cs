using AngouriMath.Core;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// Solves systems of equations exactly.
/// </summary>
/// <remarks>
/// AngouriMath solves systems as well, but not in a way the tools can use, see AngouriMathMatrixBehaviorTests: it loses solutions
/// without a word, returns the same nothing for a system without solutions and for one it cannot solve, names no condition, and
/// may neither end nor stop.<br/><br/>
/// This solver says that there is no solution only when it is proved, and that something is missing whenever it cannot tell.
/// Make one for each call of a tool, and call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="system">The system.</param>
/// <param name="issues">The issues of the result.</param>
/// <param name="logger">Hears about proofs which contradict the values of the expressions.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class EquationSystemSolver(EquationSystem system, List<string> issues, ILogger logger, CancellationToken token)
{
    /// <summary>
    /// Solves the system for its unknowns.
    /// </summary>
    /// <returns>The solutions, and whether these are all of them.</returns>
    /// <exception cref="MathComputationException">The system or its solutions are too large, or nothing decides whether a value is 0.</exception>
    public SystemSolutions Solve()
    {
        var doubtfulValues = new DoubtfulValues();
        var domain = system.Sides.All(new RealEntryTest(doubtfulValues, logger, token).IsReal) ? Domain.Real : Domain.Complex;
        var workspace = new MatrixWorkspace(domain, doubtfulValues, issues, logger, token);
        if (PolynomialSystem.Read(workspace.Arithmetic, system) is not { } polynomials)
            return SystemSolutions.UNDECIDED;

        var check = new EquationSystemCheck(workspace, system, polynomials, token);
        return polynomials.IsLinear ? this.SolveLinear(workspace, polynomials, check) : this.SolvePolynomials(workspace, polynomials, check);
    }

    /// <summary>
    /// Solves the system in the same way as linear_algebra does, so that both tools give the same answer.
    /// </summary>
    private SystemSolutions SolveLinear(MatrixWorkspace workspace, PolynomialSystem polynomials, EquationSystemCheck check)
    {
        var result = new LinearSystemAlgebra(workspace).Solve(workspace.Take(polynomials.LinearCoefficients, polynomials.Size), workspace.Take(polynomials.Constants, polynomials.Size), system.Unknowns);
        return new(result.Solutions is SolutionCount.NONE ? [] : [new(result.Entries, [])], true, SymbolicResultCheck.Combined(result.Verification, check.IsReadCorrectly()))
        {
            Condition = result.Condition,
            FreeParameters = result.FreeParameters ?? [],
        };
    }

    private SystemSolutions SolvePolynomials(MatrixWorkspace workspace, PolynomialSystem polynomials, EquationSystemCheck check)
    {
        var parameters = new SystemParameters(workspace.Arithmetic, system);
        var found = new PolynomialSystemSolver(workspace, polynomials, parameters, logger, token).Solve();
        if (found is { Solutions.Count: 0, IsComplete: false })
            return SystemSolutions.UNDECIDED;

        var solutions = new PolynomialSolutionWriter(workspace, system, parameters, issues, logger, token).Write(found.Solutions);
        var condition = workspace.Writer.ConditionOf(found.NonZeroValues);
        if (condition is not null)
            issues.Add(solutions.Count == 0 ? "For values which violate the condition, the system can have solutions." : "For values which violate the condition, the system can have no solution, or further ones.");

        // That none is missing follows from exact arithmetic, unless many digits had to decide whether a value is 0:
        var certainty = workspace.Arithmetic.IsCertain ? SymbolicVerification.PROVED : SymbolicVerification.PASSED;
        return new(solutions, found.IsComplete, SymbolicResultCheck.Combined(certainty, SymbolicResultCheck.Combined(check.AreSolutions(solutions), check.IsReadCorrectly())))
        {
            Condition = condition,
            FreeParameters = parameters.NamesOf(solutions.Select(solution => solution.FreeParameterCount).DefaultIfEmpty(0).Max()),
        };
    }
}