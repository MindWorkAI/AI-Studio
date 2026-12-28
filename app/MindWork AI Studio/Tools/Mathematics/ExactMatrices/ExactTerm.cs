namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// What an integer is multiplied by in an ExactPolynomial: a square root and a product of unknowns.
/// </summary>
/// <remarks>
/// The first bit of the root stands for i, i.e., the root of -1, and each further one for the root of a prime number of the
/// ExactRing. The bits of 2 and 3 together are the root of 6, so every root of an integer has exactly one form.
/// </remarks>
/// <param name="Roots">The prime numbers below the root, one bit for each; 0 for no root at all.</param>
/// <param name="Monomial">The unknowns.</param>
public readonly record struct ExactTerm(ulong Roots, ExactMonomial Monomial)
{
    /// <summary>
    /// The bit of i among the roots.
    /// </summary>
    public const ulong IMAGINARY_UNIT = 1;

    /// <summary>
    /// The term of a mere integer.
    /// </summary>
    public static readonly ExactTerm ONE = new(0, ExactMonomial.ONE);
}