using AIStudio.Tools.Mathematics.ExactMatrices;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Tells that two polynomials have no common root, without dividing one by the other.
/// </summary>
/// <remarks>
/// Call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="workspace">What the call computes with.</param>
/// <param name="unknown">The position of the unknown of the polynomials in the ring.</param>
public sealed class CommonRootTest(MatrixWorkspace workspace, int unknown)
{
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
    public SymbolicVerification HaveNone(ExactPolynomial first, ExactPolynomial second)
    {
        if (this.remainders.HaveCommonRoot(first, second) is { } haveCommonRoot)
            return haveCommonRoot ? SymbolicVerification.NOT_POSSIBLE : SymbolicVerification.PROVED;

        // Formulas such as cos(t) depend on each other, so only the values of the coefficients tell:
        var matrix = this.polynomials.SylvesterMatrixOf(first, second);
        return workspace.Determinants.IsOtherThanZero(new([..matrix.Entries.Select(workspace.Arithmetic.Writer.Write)], matrix));
    }
}