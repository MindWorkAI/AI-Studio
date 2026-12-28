namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Inserts a matrix into polynomials, whose variable is one of the unknowns of the ring.
/// </summary>
/// <param name="arithmetic">The arithmetic the matrix and the polynomials belong to.</param>
/// <param name="unknown">The position of the unknown in the ring. No entry of a matrix contains it.</param>
public sealed class MatrixPolynomials(ExactArithmetic arithmetic, int unknown)
{
    private readonly MatrixArithmetic matrices = new(arithmetic);

    /// <summary>
    /// Multiplies vectors by the value which a polynomial has for a matrix.
    /// </summary>
    /// <param name="polynomial">The polynomial.</param>
    /// <param name="matrix">The matrix, with as many rows as columns.</param>
    /// <param name="vectors">The vectors, one in each column. The identity matrix gives the value of the polynomial itself.</param>
    /// <returns>The products, one in each column.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactMatrix Apply(ExactPolynomial polynomial, ExactMatrix matrix, ExactMatrix vectors)
    {
        var coefficients = polynomial.CoefficientsOf(unknown);
        var product = this.matrices.Scale(vectors, ExactFraction.Of(coefficients[^1]));
        for (var exponent = coefficients.Count - 2; exponent >= 0; exponent--)
            product = this.Next(matrix, product, vectors, coefficients[exponent]);

        return product;
    }

    /// <summary>
    /// Turns a vector which a polynomial of a matrix makes 0 into an eigenvector for a root of this polynomial.
    /// </summary>
    /// <remarks>
    /// With p for the polynomial and A for the matrix, x * I - A divides p(x) * I - p(A), and the quotient is a polynomial of x whose
    /// coefficients are matrices. Multiplied by a vector u with p(A)*u = 0, this says: (x * I - A) * v(x) = p(x) * u. So for each
    /// root of p, v(x) is an eigenvector, unless it is 0. Computing it takes no root, but only products of the matrix with vectors.
    /// </remarks>
    /// <param name="polynomial">The polynomial, whose degree is at least 1.</param>
    /// <param name="matrix">The matrix, with as many rows as columns.</param>
    /// <param name="vector">The vector, a single column.</param>
    /// <param name="root">The root, or the unknown itself for all roots at once.</param>
    /// <returns>The eigenvector. In case of the unknown, its degree is smaller than that of the polynomial.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactMatrix EigenvectorOf(ExactPolynomial polynomial, ExactMatrix matrix, ExactMatrix vector, ExactFraction root)
    {
        var coefficients = polynomial.CoefficientsOf(unknown);
        var term = this.matrices.Scale(vector, ExactFraction.Of(coefficients[^1]));
        var value = term;
        for (var exponent = coefficients.Count - 2; exponent > 0; exponent--)
        {
            term = this.Next(matrix, term, vector, coefficients[exponent]);
            value = this.matrices.Add(this.matrices.Scale(value, root), term);
        }

        return value;
    }

    private ExactMatrix Next(ExactMatrix matrix, ExactMatrix product, ExactMatrix vectors, ExactPolynomial coefficient)
    {
        var next = this.matrices.Multiply(matrix, product);
        return coefficient.IsZero ? next : this.matrices.Add(next, this.matrices.Scale(vectors, ExactFraction.Of(coefficient)));
    }
}