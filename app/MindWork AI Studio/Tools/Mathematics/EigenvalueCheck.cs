using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Checks the eigenvalues of a matrix, starting from the expressions as they were read.
/// </summary>
/// <remarks>
/// The eigenvalues are complete and right when the matrix has the blocks it was taken apart into, each block has its characteristic
/// polynomial, the product of the factors is that of these polynomials, and every value is a root of its factor. The factors have no
/// common root, see PolynomialFactors, so each root occurs as often as its factor does.<br/><br/>
/// Call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="check">Compares two expressions.</param>
/// <param name="determinants">Checks characteristic polynomials.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class EigenvalueCheck(SymbolicResultCheck check, DeterminantCheck determinants, CancellationToken token)
{
    private const string SUBJECT = "The result";

    private static readonly Entity ZERO = Entity.Number.Integer.Zero;

    /// <summary>
    /// Checks all eigenvalues of a matrix.
    /// </summary>
    /// <param name="spectrum">The eigenvalues and where they come from.</param>
    /// <returns>What the check found.</returns>
    public SymbolicVerification AreEigenvalues(MatrixSpectrum spectrum)
    {
        IEnumerable<Func<SymbolicVerification>> checks =
        [
            () => HasBlocks(spectrum.Matrix, spectrum.Blocks) ? SymbolicVerification.PROVED : this.AreZerosBelow(spectrum.Matrix, spectrum.Blocks),
            ..spectrum.Blocks.Select((block, index) => (Func<SymbolicVerification>)(() => determinants.IsCharacteristicPolynomial(spectrum.Shifted.Part(block, block), spectrum.Variable, spectrum.BlockPolynomials[index]))),
            () => this.IsProductOfFactors(spectrum),
            ..spectrum.Eigenvalues.Where(eigenvalue => eigenvalue.Value is not null).Select((eigenvalue, index) => (Func<SymbolicVerification>)(() => this.IsRoot(eigenvalue, index + 1, spectrum))),
        ];

        var verification = SymbolicVerification.PROVED;
        foreach (var next in checks)
        {
            token.ThrowIfCancellationRequested();
            verification = SymbolicResultCheck.Combined(verification, next());
            if (verification is SymbolicVerification.FAILED)
                break;
        }

        return verification;
    }

    private static IEnumerable<Entity> EntriesBelow(MatrixOperand matrix, IReadOnlyList<int[]> blocks) =>
        from index in Enumerable.Range(0, blocks.Count)
        from row in blocks[index]
        from column in blocks.Take(index).SelectMany(block => block)
        select matrix[row, column];

    private static bool HasBlocks(MatrixOperand matrix, IReadOnlyList<int[]> blocks) => EntriesBelow(matrix, blocks).All(ZERO.Equals);

    private SymbolicVerification AreZerosBelow(MatrixOperand matrix, IReadOnlyList<int[]> blocks) => EntriesBelow(matrix, blocks)
        .Aggregate(SymbolicVerification.PROVED, (verification, entry) => SymbolicResultCheck.Combined(verification, check.Holds(entry, ZERO, SUBJECT, "an entry which has to be 0", "the expected one")));

    /// <summary>
    /// Whether the factors, each as often as its multiplicity says, make up the characteristic polynomial.
    /// </summary>
    private SymbolicVerification IsProductOfFactors(MatrixSpectrum spectrum)
    {
        var product = spectrum.Eigenvalues.DistinctBy(eigenvalue => eigenvalue.Factor.Polynomial).Select(eigenvalue => PowerOf(eigenvalue.FactorAsMonic, eigenvalue.Factor.Multiplicity));
        return check.Holds(spectrum.BlockPolynomials.Aggregate((all, one) => all * one), product.Aggregate((all, one) => all * one), SUBJECT, "the characteristic polynomial", "the product of its factors");
    }

    private static Entity PowerOf(Entity value, int exponent) => exponent == 1 ? value : MathS.Pow(value, exponent);

    /// <summary>
    /// Whether a value is a root of its factor.
    /// </summary>
    private SymbolicVerification IsRoot(ExactEigenvalue eigenvalue, int number, MatrixSpectrum spectrum)
    {
        var value = eigenvalue.FactorAsMonic.Substitute(spectrum.Variable, eigenvalue.Expression);
        return RootIdentity.IsProvedZero(value) ? SymbolicVerification.PROVED : check.Holds(value, ZERO, $"Eigenvalue {number}", "its value in the characteristic polynomial", "the expected one");
    }
}