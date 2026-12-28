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
        return PolynomialSystem.Read(workspace.Arithmetic, system) is { IsLinear: true } polynomials ? this.SolveLinear(workspace, polynomials) : SystemSolutions.UNDECIDED;
    }

    /// <summary>
    /// Solves the system in the same way as linear_algebra does, so that both tools give the same answer.
    /// </summary>
    private SystemSolutions SolveLinear(MatrixWorkspace workspace, PolynomialSystem polynomials)
    {
        var result = new LinearSystemAlgebra(workspace).Solve(workspace.Take(polynomials.LinearCoefficients, polynomials.Size), workspace.Take(polynomials.Constants, polynomials.Size), system.Unknowns);
        var verification = SymbolicResultCheck.Combined(result.Verification, this.IsReadCorrectly(workspace, polynomials));
        return new(result.Solutions is SolutionCount.NONE ? [] : [new(result.Entries, [])], true, verification)
        {
            Condition = result.Condition,
            FreeParameters = result.FreeParameters ?? [],
        };
    }

    /// <summary>
    /// Checks that the coefficients say the same as the equations of the model. All other checks start from the coefficients.
    /// </summary>
    private SymbolicVerification IsReadCorrectly(MatrixWorkspace workspace, PolynomialSystem polynomials) => system.Equations
        .Select((equation, index) => workspace.ResultCheck.Holds(equation.Left - equation.Right, polynomials.DifferenceOf(index), $"Equation {index + 1}", "the difference of its sides", "the one the tool solved"))
        .Aggregate(SymbolicVerification.PROVED, SymbolicResultCheck.Combined);
}