using AngouriMath;
using AngouriMath.Core;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Checks the exact results of the tools: by a proof where there is one, and numerically otherwise.
/// </summary>
/// <remarks>
/// A proof holds for the numbers of the domain, and it uses no rule with conditions, see IdentityProver: a result which needs
/// one keeps to the numeric check. A counterexample fails a result even when the numeric check passed, since that one
/// looks at positive values only, and AngouriMath leaves out conditions: a^(2/3) solves x^(3/2) = a for no negative a.
/// The issues then say where the result fails, and that it holds for positive values, so that the model can still
/// give it with this restriction.<br/><br/>
/// Over the real numbers, a value such as sqrt(-2) says nothing, neither for a result nor against it. A result with such
/// numbers is therefore checked over the complex ones.<br/><br/>
/// Make one for each call of a tool: the limits of a proof hold for all results of a call together. Check first what
/// matters most, since later results get the numeric check only once a limit is reached.
/// </remarks>
/// <param name="domain">Whether the variables stand for real or for complex numbers.</param>
/// <param name="issues">The issues of the result, which take the counterexamples.</param>
/// <param name="logger">Hears about proofs which contradict the values of the expressions.</param>
public sealed class SymbolicResultCheck(Domain domain, List<string> issues, ILogger logger)
{
    private readonly IdentityProver prover = new(domain, false, logger);

    private int remainingSolutionNodes = MathLimits.MAX_CHECKED_SOLUTION_NODES;

    private bool leftOutSolutions;

    /// <summary>
    /// Checks whether a transformed expression equals the original one.
    /// </summary>
    /// <param name="expression">The original expression.</param>
    /// <param name="result">What it was transformed into.</param>
    /// <returns>What the check found.</returns>
    public SymbolicVerification IsEqual(Entity expression, Entity result) => this.Holds(expression, result, "The result", "the expression", "the result");

    /// <summary>
    /// Checks whether a part of a result still equals its form before it was simplified.
    /// </summary>
    /// <param name="raw">The part as its definition gives it.</param>
    /// <param name="simplified">The simplified part.</param>
    /// <param name="subject">What does not hold when they differ, as an issue names it, e.g., Entry 3 of the result.</param>
    /// <param name="noun">What an issue calls the part, e.g., entry.</param>
    /// <returns>What the check found.</returns>
    public SymbolicVerification IsSimplified(Entity raw, Entity simplified, string subject, string noun) => this.Holds(raw, simplified, subject, $"the {noun} before simplifying it", $"the simplified {noun}");

    /// <summary>
    /// Checks whether two expressions are equal, one of which a result or a part of it.
    /// </summary>
    /// <param name="left">One expression.</param>
    /// <param name="right">The other expression.</param>
    /// <param name="subject">What does not hold when they differ, as an issue names it, e.g., Entry 3 of the result.</param>
    /// <param name="leftName">What an issue calls the one expression, e.g., the entry before simplifying it.</param>
    /// <param name="rightName">What an issue calls the other expression.</param>
    /// <returns>What the check found.</returns>
    public SymbolicVerification Holds(Entity left, Entity right, string subject, string leftName, string rightName)
    {
        var numeric = NumericCheck.AreEqual(left, right);
        var proof = this.prover.Prove(left, right);
        if (proof.Counterexample is { } counterexample)
        {
            issues.Add(Describe(counterexample, subject, leftName, rightName, numeric));
            return SymbolicVerification.FAILED;
        }

        return Of(proof, numeric);
    }

    /// <summary>
    /// Checks whether an antiderivative has the integrand as its derivative.
    /// </summary>
    /// <remarks>
    /// The derivative of a proof comes from the same library as the antiderivative. Therefore, a proof counts only
    /// when the central difference agrees as well, which does without the rules of the library.
    /// </remarks>
    /// <param name="antiderivative">The antiderivative.</param>
    /// <param name="integrand">The function which was integrated.</param>
    /// <param name="variable">The variable of the integral.</param>
    /// <returns>What the check found.</returns>
    public SymbolicVerification IsAntiderivative(Entity antiderivative, Entity integrand, Entity.Variable variable)
    {
        var numeric = NumericCheck.IsDerivativeOf(integrand, antiderivative, variable);
        if (DerivativeOf(antiderivative, variable) is not { } derivative)
            return Of(numeric);

        var proof = this.prover.Prove(integrand, derivative);
        if (proof.Counterexample is { } counterexample)
        {
            issues.Add(Describe(counterexample, "The result", "the integrand", "the derivative of the result", numeric));
            return SymbolicVerification.FAILED;
        }

        return proof.Verdict is IdentityVerdict.PROVED && numeric is NumericCheckOutcome.PASSED ? SymbolicVerification.PROVED : Of(numeric);
    }

    /// <summary>
    /// Checks a solution by inserting it into the equation.
    /// </summary>
    /// <remarks>
    /// A family of solutions holds only for the values of its index, such as every integer n. IdentityProver knows no
    /// such restriction and would refute it with a fraction, so for a family, only a proof which holds for any number counts.
    /// </remarks>
    /// <param name="equation">The equation.</param>
    /// <param name="variable">The variable it was solved for.</param>
    /// <param name="solution">The solution.</param>
    /// <param name="number">The position of the solution in the result, from 1.</param>
    /// <returns>What the check found.</returns>
    public SymbolicVerification IsSolution(Entity.Equalsf equation, Entity.Variable variable, SolutionMember solution, int number)
    {
        var left = equation.Left.Substitute(variable, solution.Value);
        var right = equation.Right.Substitute(variable, solution.Value);
        if (solution.Indices.Count > 0)
            return this.HoldsForFamily(left, right, solution.Indices, null, number);

        if (!this.CanCheckSolution(left, right, number))
            return SymbolicVerification.NOT_POSSIBLE;

        var numeric = NumericCheck.AreEqual(left, right);
        var proof = this.prover.Prove(left, right);
        if (proof.Counterexample is { } counterexample)
        {
            issues.Add(Describe(counterexample, $"Solution {number}", "the left side of the equation", "the right side", numeric));
            return SymbolicVerification.FAILED;
        }

        return Of(proof, numeric);
    }

    /// <summary>
    /// Checks a family of solutions, or a solution with a condition, which was inserted into an equation already.
    /// </summary>
    /// <param name="left">The left side of the equation with the solution.</param>
    /// <param name="right">The right side.</param>
    /// <param name="indices">The indices of the family. Empty for a single solution.</param>
    /// <param name="condition">The condition of the solution, or null for none.</param>
    /// <param name="number">The position of the solution in the result, from 1.</param>
    /// <returns>What the check found.</returns>
    public SymbolicVerification HoldsForFamily(Entity left, Entity right, IReadOnlyList<SolutionIndex> indices, Entity? condition, int number)
    {
        if (!this.CanCheckSolution(left, right, number))
            return SymbolicVerification.NOT_POSSIBLE;

        var numeric = NumericCheck.AreEqual(left, right, indices, condition);
        return numeric is NumericCheckOutcome.PASSED && RationalIdentity.Decide(left, right).Verdict is IdentityVerdict.PROVED ? SymbolicVerification.PROVED : Of(numeric);
    }

    /// <summary>
    /// Counts the size of an inserted solution against the limit of the call.
    /// </summary>
    private bool CanCheckSolution(Entity left, Entity right, int number)
    {
        if (this.remainingSolutionNodes <= 0)
        {
            if (!this.leftOutSolutions)
                issues.Add($"The tool did not check the solutions from number {number} on, since there are too many.");

            this.leftOutSolutions = true;
            return false;
        }

        this.remainingSolutionNodes -= left.Nodes.Count() + right.Nodes.Count();
        return true;
    }

    /// <summary>
    /// The verification a numeric check allows.
    /// </summary>
    /// <param name="outcome">What the numeric check found.</param>
    /// <returns>The verification, which never says that something is proved.</returns>
    public static SymbolicVerification Of(NumericCheckOutcome outcome) => outcome switch
    {
        NumericCheckOutcome.PASSED => SymbolicVerification.PASSED,
        NumericCheckOutcome.FAILED => SymbolicVerification.FAILED,
        _ => SymbolicVerification.NOT_POSSIBLE,
    };

    /// <summary>
    /// The verification a proof without a counterexample allows, next to the numeric check.
    /// </summary>
    /// <remarks>
    /// Where the values are complex, the numeric check may find a difference which says nothing about real numbers:
    /// sqrt(-x) * sqrt(-x - 1) = sqrt(x^2 + x) holds for all real x for which the left side is real, but not for x = 1.
    /// </remarks>
    private static SymbolicVerification Of(IdentityProof proof, NumericCheckOutcome numeric)
    {
        if (proof.Verdict is IdentityVerdict.PROVED)
            return SymbolicVerification.PROVED;

        return numeric is NumericCheckOutcome.FAILED && proof.IsNumericallyEqual ? SymbolicVerification.PASSED : Of(numeric);
    }

    /// <summary>
    /// The verification of two parts together, which is only as good as the worse one.
    /// </summary>
    /// <param name="first">The verification of one part.</param>
    /// <param name="second">The verification of the other part.</param>
    /// <returns>The verification of both.</returns>
    public static SymbolicVerification Combined(SymbolicVerification first, SymbolicVerification second) => (first, second) switch
    {
        (SymbolicVerification.FAILED, _) or (_, SymbolicVerification.FAILED) => SymbolicVerification.FAILED,
        (SymbolicVerification.NOT_POSSIBLE, _) or (_, SymbolicVerification.NOT_POSSIBLE) => SymbolicVerification.NOT_POSSIBLE,
        (SymbolicVerification.PASSED, _) or (_, SymbolicVerification.PASSED) => SymbolicVerification.PASSED,
        _ => SymbolicVerification.PROVED,
    };

    private static Entity? DerivativeOf(Entity antiderivative, Entity.Variable variable)
    {
        try
        {
            return antiderivative.Differentiate(variable);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// Says where a result fails, and whether it holds for positive values, which is what a formula with a length or a mass needs.
    /// </summary>
    private static string Describe(IdentityCounterexample counterexample, string subject, string leftName, string rightName, NumericCheckOutcome numeric)
    {
        var left = MathFormatting.FormatNumber(counterexample.Left, counterexample.Digits);
        var right = MathFormatting.FormatNumber(counterexample.Right, counterexample.Digits);
        if (counterexample.Point.Count == 0)
            return $"{subject} does not hold: {leftName} is {left}, and {rightName} {right}.";

        var point = string.Join(", ", counterexample.Point.Select(pair => $"{pair.Key.Name} = {MathFormatting.ToText(pair.Value, "A value of the counterexample")}"));
        var positiveValues = numeric is NumericCheckOutcome.PASSED ? " It does hold at all positive values the tool compared." : string.Empty;
        return $"{subject} does not hold for {point}: there, {leftName} is {left}, and {rightName} {right}.{positiveValues}";
    }
}