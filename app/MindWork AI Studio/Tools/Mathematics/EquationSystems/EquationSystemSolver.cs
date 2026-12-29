using AngouriMath;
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
        var functions = new SystemFunctions(system);
        if (functions.All.Count > 0 && this.SolveIdentities() is { } everything)
            return everything;

        var polynomials = new PolynomialSystem(workspace.Arithmetic, functions);
        var check = new EquationSystemCheck(workspace, functions, polynomials, token);
        return polynomials.IsLinear ? this.SolveLinear(workspace, polynomials, check) : this.SolveNonlinear(workspace, functions, polynomials, check);
    }

    /// <summary>
    /// Solves a system whose equations hold for all values of the unknowns, such as sin(x)^2 + cos(x)^2 = 1.
    /// </summary>
    /// <remarks>
    /// Otherwise, the answer would say so only in a roundabout way: this one is x = p_1 for sin(p_1) = sqrt(1 - cos(p_1)^2), and once more for the other sign of the root.
    /// </remarks>
    /// <returns>The solution, or null when that is not proved for every equation.</returns>
    private SystemSolutions? SolveIdentities()
    {
        var prover = new IdentityProver(Domain.Complex, false, logger);
        if (system.Equations.Any(equation => prover.Prove(equation.Left, equation.Right).Verdict is not IdentityVerdict.PROVED))
            return null;

        Entity condition = Entity.Boolean.True;
        foreach (var equation in system.Equations)
        {
            token.ThrowIfCancellationRequested();
            if (IdentityPoints.ConditionOf(equation.Left, equation.Right, Domain.Complex) is not { } ofEquation)
                return null;

            condition = new Entity.Andf(condition, ofEquation).InnerSimplified;
        }

        var parameters = LinearSystemAlgebra.ParametersFor(system.Unknowns.Count, [..system.Sides, ..system.Unknowns]);
        return new([new(parameters, [])
        {
            FreeParameterCount = parameters.Length,
            Condition = condition.Equals(Entity.Boolean.True) ? null : system.Unknowns.Zip(parameters).Aggregate(condition, (rest, pair) => rest.Substitute(pair.First, pair.Second)),
        }], true, SymbolicVerification.PROVED)
        {
            FreeParameters = [..parameters.Select(parameter => parameter.Name)],
        };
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

    private SystemSolutions SolveNonlinear(MatrixWorkspace workspace, SystemFunctions functions, PolynomialSystem polynomials, EquationSystemCheck check)
    {
        var parameters = new SystemParameters(workspace.Arithmetic, functions);
        var found = new PolynomialSystemSolver(workspace, polynomials, parameters, logger, token).Solve();
        if (functions.All.Count > 0)
            found = new FunctionSystemSolver(workspace, functions, parameters, logger, token).Solve(found);

        if (found is { Solutions.Count: 0, IsComplete: false })
            return SystemSolutions.UNDECIDED;

        var solutions = new PolynomialSolutionWriter(workspace, system, parameters, issues, logger, token).Write(found.Solutions);
        var condition = workspace.Writer.ConditionOf(found.NonZeroValues);
        if (condition is not null)
            issues.Add(solutions.Count == 0 ? "For values which violate the condition, there can be solutions." : "For values which violate the condition, there can be no solution, or further ones.");

        // That none is missing follows from exact arithmetic, unless many digits had to decide whether a value is 0, or AngouriMath found the inverse of a function:
        var certainty = workspace.Arithmetic.IsCertain && (functions.All.Count == 0 || solutions.Count == 0) ? SymbolicVerification.PROVED : SymbolicVerification.PASSED;
        return new(solutions, found.IsComplete, SymbolicResultCheck.Combined(certainty, SymbolicResultCheck.Combined(check.AreSolutions(solutions), check.IsReadCorrectly())))
        {
            Condition = condition,
            FreeParameters = parameters.NamesOf(solutions.Select(solution => solution.FreeParameterCount).DefaultIfEmpty(0).Max()),
        };
    }
}