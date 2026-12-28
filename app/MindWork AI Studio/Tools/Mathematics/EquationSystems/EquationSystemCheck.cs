using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// Checks the solutions of a system by inserting them into the equations as they were read.
/// </summary>
/// <remarks>
/// Call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="workspace">What the call computes with.</param>
/// <param name="functions">The system with its functions.</param>
/// <param name="polynomials">The same system as the tool solved it.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class EquationSystemCheck(MatrixWorkspace workspace, SystemFunctions functions, PolynomialSystem polynomials, CancellationToken token)
{
    private readonly EquationSystem system = functions.System;

    /// <summary>
    /// What the check of an equation found. With sin(x) = 1/3 and sin(y) = 1/3, each value of x occurs in several solutions.
    /// </summary>
    private readonly Dictionary<Entity.Equalsf, SymbolicVerification> knownFamilies = [];

    private double remainingDigits = MathLimits.MAX_IDENTITY_DIGITS_PER_CALL;

    /// <summary>
    /// Checks that the tool solved what the equations say. Everything it finds out starts from there.
    /// </summary>
    /// <returns>What the check found.</returns>
    public SymbolicVerification IsReadCorrectly() => this.ForEach(functions.Polynomials, (equation, index) => workspace.ResultCheck.Holds(
        equation.Left - equation.Right,
        workspace.Arithmetic.Writer.Write(polynomials.Differences[index]),
        $"Equation {index + 1}",
        "the difference of its sides",
        "the one the tool solved"));

    /// <summary>
    /// Checks the solutions, each with every equation.
    /// </summary>
    /// <param name="solutions">The solutions in the order of the result.</param>
    /// <returns>What the check found.</returns>
    public SymbolicVerification AreSolutions(IReadOnlyList<SystemSolution> solutions)
    {
        var verification = SymbolicVerification.PROVED;
        for (var index = 0; index < solutions.Count && verification is not SymbolicVerification.FAILED; index++)
        {
            var solution = solutions[index];
            var number = index + 1;
            var name = $"Solution {number}";
            verification = SymbolicResultCheck.Combined(verification, this.ForEach(this.system, (equation, position) => solution.Roots is { } roots
                ? this.HoldsForRoots(equation, solution, roots, name, position)
                : this.Holds(equation, solution, name, number, position)));
        }

        return verification;
    }

    private SymbolicVerification Holds(Entity.Equalsf equation, SystemSolution solution, string name, int number, int position)
    {
        var left = this.Insert(equation.Left, solution);
        var right = this.Insert(equation.Right, solution);
        if (solution.Indices.Count == 0 && RootIdentity.IsProvedZero(left - right))
            return SymbolicVerification.PROVED;

        if (solution.Condition is not null)
            return workspace.ResultCheck.HoldsForFamily(left, right, solution.Indices, solution.Condition, number);

        if (solution.Indices.Count == 0)
            return workspace.ResultCheck.Holds(left, right, name, $"the left side of equation {position + 1}", "the right side");

        var inserted = new Entity.Equalsf(left, right);
        if (!this.knownFamilies.TryGetValue(inserted, out var verification))
            this.knownFamilies[inserted] = verification = workspace.ResultCheck.HoldsForFamily(left, right, solution.Indices, null, number);

        return verification;
    }

    /// <summary>
    /// Checks a solution whose values are polynomials of a root: the difference of both sides has to be a multiple of the polynomial.
    /// </summary>
    private SymbolicVerification HoldsForRoots(Entity.Equalsf equation, SystemSolution solution, SystemRoots roots, string name, int position)
    {
        var reader = workspace.Arithmetic.Reader;
        var unknown = this.system.Unknowns.Index().Single(pair => pair.Item == roots.Unknown).Index;
        var values = this.system.Unknowns.Index().Where(pair => pair.Index != unknown).ToDictionary(pair => pair.Index, pair => reader.Read(solution.Values[pair.Index]));
        var difference = polynomials.Differences[position];
        var numerator = this.Insert(difference.Numerator, values);
        var denominator = this.Insert(difference.Denominator, values);
        var polynomial = reader.Read(roots.Polynomial).Numerator;
        var quotient = new UnivariatePolynomials(workspace.Arithmetic, unknown).Divide(numerator, polynomial).Quotient;
        var writer = workspace.Arithmetic.Writer;
        var insertedDifference = this.Insert(equation.Left, solution) - this.Insert(equation.Right, solution);
        var multiple = roots.Polynomial * writer.Write(quotient) / writer.Write(denominator);
        if (RootIdentity.IsProvedZero(insertedDifference - multiple))
            return SymbolicVerification.PROVED;

        // Without other variables, both sides are fractions of polynomials in one unknown. They differ at nearly every point when they are
        // not equal, so the positive ones suffice, and nothing but RationalIdentity could prove more:
        if (MathVariables.FreeIn(insertedDifference - multiple).All(variable => variable == roots.Unknown) && NumericCheck.AreEqual(insertedDifference, multiple) is NumericCheckOutcome.PASSED)
            return RationalIdentity.Decide(insertedDifference, multiple, ref this.remainingDigits).Verdict is IdentityVerdict.PROVED ? SymbolicVerification.PROVED : SymbolicVerification.PASSED;

        return workspace.ResultCheck.Holds(insertedDifference, multiple, name, $"the difference of both sides of equation {position + 1}", "the multiple of the polynomial");
    }

    private ExactFraction Insert(ExactPolynomial polynomial, IReadOnlyDictionary<int, ExactFraction> values) => values
        .Aggregate(ExactFraction.Of(polynomial), (value, pair) => new ExactSubstitution(workspace.Arithmetic, pair.Key, pair.Value).Into(value));

    private Entity Insert(Entity side, SystemSolution solution) => this.system.Unknowns.Zip(solution.Values).Aggregate(side, (expression, pair) => expression.Substitute(pair.First, pair.Second));

    private SymbolicVerification ForEach(EquationSystem checkedSystem, Func<Entity.Equalsf, int, SymbolicVerification> check)
    {
        var verification = SymbolicVerification.PROVED;
        for (var index = 0; index < checkedSystem.Equations.Count && verification is not SymbolicVerification.FAILED; index++)
        {
            token.ThrowIfCancellationRequested();
            verification = SymbolicResultCheck.Combined(verification, check(checkedSystem.Equations[index], index));
        }

        return verification;
    }
}