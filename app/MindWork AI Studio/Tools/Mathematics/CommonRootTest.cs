using AIStudio.Tools.Mathematics.ExactMatrices;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Tells that two polynomials have no common root, or that no root of a polynomial occurs several times, without dividing one by the other.
/// </summary>
/// <remarks>
/// Call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="workspace">What the call computes with.</param>
/// <param name="unknown">The position of the unknown of the polynomials in the ring.</param>
public sealed class CommonRootTest(MatrixWorkspace workspace, int unknown)
{
    /// <summary>
    /// The most rows of a determinant which tells whether there is a common root, i.e., the largest sum of both degrees.
    /// </summary>
    /// <remarks>
    /// On a Mac, 60 rows take half a second, but 120 rows 4 seconds, and 300 rows 17. Dividing instead is no way out, since the coefficients
    /// grow with every step: with pi and e among them, it takes minutes.
    /// </remarks>
    private const int MAX_DETERMINANT_ROWS = 60;

    private const string REASON = "since there are values such as sin(1), 2^(1/3), or many different square roots among the coefficients.";

    private readonly UnivariatePolynomials polynomials = new(workspace.Arithmetic, unknown);

    private readonly ModularPolynomials remainders = new(workspace.Arithmetic.Ring, unknown);

    /// <summary>
    /// Checks whether two polynomials have no common root.
    /// </summary>
    /// <remarks>
    /// With variables, the answer is about nearly all of their values: x - a and x - 1 have a common root only for a = 1.
    /// </remarks>
    /// <param name="first">One polynomial, other than 0.</param>
    /// <param name="second">The other polynomial, other than 0. At least one of the two contains the unknown.</param>
    /// <returns>Proved or passed when they have none, and not possible when they seem to have one.</returns>
    /// <exception cref="MathComputationException">The degrees are too large to tell.</exception>
    public SymbolicVerification HaveNone(ExactPolynomial first, ExactPolynomial second) =>
        this.CompareRemainders(first, second)
        ?? this.CompareValues(first, second)
        ?? throw new MathComputationException($"The tool cannot tell whether two polynomials with the degrees {this.polynomials.DegreeOf(first)} and {this.polynomials.DegreeOf(second)} have a common root, {REASON}");

    /// <summary>
    /// Checks whether no root of a polynomial occurs several times, i.e., whether it has none in common with its derivative.
    /// </summary>
    /// <param name="polynomial">The polynomial, whose degree is at least 2.</param>
    /// <returns>Proved or passed when none does, and not possible when one seems to.</returns>
    /// <exception cref="MathComputationException">The degree is too large to tell.</exception>
    public SymbolicVerification HasNoneTwice(ExactPolynomial polynomial)
    {
        var derivative = this.polynomials.DerivativeOf(polynomial);
        if ((this.CompareRemainders(polynomial, derivative) ?? this.CompareValues(polynomial, derivative)) is { } verification)
            return verification;

        return this.HasCertainRoots(polynomial)
            ? SymbolicVerification.PROVED
            : throw new MathComputationException($"The tool cannot tell whether a root of the polynomial with the degree {this.polynomials.DegreeOf(polynomial)} occurs several times, {REASON}");
    }

    private SymbolicVerification? CompareRemainders(ExactPolynomial first, ExactPolynomial second) => this.remainders.HaveCommonRoot(first, second) switch
    {
        true => SymbolicVerification.NOT_POSSIBLE,
        false => SymbolicVerification.PROVED,
        null => null,
    };

    /// <summary>
    /// Formulas such as cos(t) depend on each other, so only the values of the coefficients tell.
    /// </summary>
    /// <returns>What the values tell, or null when it takes too much work.</returns>
    private SymbolicVerification? CompareValues(ExactPolynomial first, ExactPolynomial second)
    {
        if (this.polynomials.DegreeOf(first) + this.polynomials.DegreeOf(second) > MAX_DETERMINANT_ROWS)
            return null;

        var matrix = this.polynomials.SylvesterMatrixOf(first, second);
        return workspace.Determinants.IsOtherThanZero(new([..matrix.Entries.Select(workspace.Arithmetic.Writer.Write)], matrix));
    }

    /// <summary>
    /// Whether the digits of all roots are certain, which they only are when the roots are different.
    /// </summary>
    private bool HasCertainRoots(ExactPolynomial polynomial) =>
        polynomial.Unknowns.All(other => other == unknown || workspace.Arithmetic.Ring.Unknowns[other].Kind is not (ExactUnknownKind.VARIABLE or ExactUnknownKind.FUNCTION))
        && workspace.Roots.Find(polynomial, unknown) is not null;
}