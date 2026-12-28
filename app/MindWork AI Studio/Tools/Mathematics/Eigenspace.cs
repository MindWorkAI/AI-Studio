using AIStudio.Tools.Mathematics.ExactMatrices;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// The eigenvectors of a matrix which belong to an eigenvalue, or to several of them which are the roots of the same polynomial.
/// </summary>
/// <param name="Eigenvalue">The eigenvalue.</param>
/// <param name="Vectors">The eigenvectors, one in each column. For the roots of a polynomial, the entries are polynomials of the same variable: with a root in its place, they give the eigenvectors which belong to this root.</param>
/// <param name="Independence">How far it was checked that none of the vectors is 0 or a sum of the others.</param>
/// <param name="NonZeroValues">What must not be 0, so that all of this holds. Only values with variables mean something.</param>
public sealed record Eigenspace(ExactEigenvalue Eigenvalue, MatrixOperand Vectors, SymbolicVerification Independence, IReadOnlyList<ExactPolynomial> NonZeroValues)
{
    /// <summary>
    /// A part of a matrix whose determinant has to be other than 0, so that there are no further eigenvectors; null when there are as many as the multiplicity allows.
    /// </summary>
    /// <remarks>
    /// The matrix is A - x * I for an eigenvalue x, and p(A) for the roots of a polynomial p.
    /// </remarks>
    public MatrixOperand? Bound { get; init; }

    /// <summary>
    /// For the roots of a polynomial of degree d, the coefficient of x^(d-1) in each entry of the vectors, which has no higher power; without any entry for a value.
    /// </summary>
    public MatrixOperand LastCoefficients { get; init; } = new([], ExactMatrix.Of(0, 0, (_, _) => ExactFraction.ZERO));

    /// <summary>
    /// How many eigenvectors belong to the eigenvalue, or to each of the roots.
    /// </summary>
    public int Dimension => this.Vectors.ColumnCount;
}