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

    private static readonly Entity ONE = Entity.Number.Integer.One;

    private static readonly Entity.Number.Rational HALF = (Entity.Number.Rational)(ONE / 2).InnerSimplified;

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
        if (IsProvedRoot(eigenvalue.Expression, eigenvalue.FactorAsMonic, spectrum.Variable))
            return SymbolicVerification.PROVED;

        return check.Holds(eigenvalue.FactorAsMonic.Substitute(spectrum.Variable, eigenvalue.Expression), ZERO, $"Eigenvalue {number}", "its value in the characteristic polynomial", "the expected one");
    }

    /// <summary>
    /// Proves that a value with a single square root, or with i, is a root of a polynomial.
    /// </summary>
    /// <remarks>
    /// IdentityProver sees sqrt(33) as a value nobody knows anything about. So a variable u takes the place of the root, or of its
    /// product with i. The value then is r + s*u, and the polynomial at this value has to be a multiple of u^2 - 33, whose other factor
    /// is s^2 for a polynomial beginning with x^2. That is an identity of polynomials, and u = sqrt(33) makes it 0.
    /// </remarks>
    private static bool IsProvedRoot(Entity value, Entity polynomial, Entity.Variable variable)
    {
        Entity.Powf[] roots = [..value.Nodes.OfType<Entity.Powf>().Where(IsSquareRoot).Distinct()];
        var isComplex = value.Nodes.Any(IsImaginary);
        if (roots.Length > 1 || polynomial.Nodes.Any(node => IsImaginary(node) || node is Entity.Powf power && IsSquareRoot(power)))
            return false;

        HashSet<string> used = [..MathVariables.FreeIn(polynomial).Concat(MathVariables.FreeIn(value)).Select(name => name.Name)];
        used.Add(variable.Name);
        var root = MathS.Var(Enumerable.Range(1, used.Count + 1).Select(number => $"u_{number}").First(name => !used.Contains(name)));
        used.Add(root.Name);
        var imaginary = MathS.Var(Enumerable.Range(1, used.Count + 1).Select(number => $"u_{number}").First(name => !used.Contains(name)));

        var written = value.Replace(node => node switch
        {
            Entity.Powf power when IsSquareRoot(power) => root,
            Entity.Number.Complex number when IsImaginary(number) => number.RealPart + number.ImaginaryPart * imaginary,
            _ => node,
        });

        var factor = At(ONE) - At(ZERO);
        var unit = (roots.Length == 0 ? ONE : root) * (isComplex ? imaginary : ONE);
        var square = (roots.Length == 0 ? ONE : roots[0].Base) * (isComplex ? -ONE : ONE);
        return RationalIdentity.Decide(polynomial.Substitute(variable, written), MathS.Sqr(factor) * (MathS.Sqr(unit) - square)).Verdict is IdentityVerdict.PROVED;

        Entity At(Entity number) => written.Substitute(root, number).Substitute(imaginary, number);
    }

    private static bool IsSquareRoot(Entity.Powf power) => HALF.Equals(power.Exponent.InnerSimplified);

    private static bool IsImaginary(Entity node) => node is Entity.Number.Complex and not Entity.Number.Real;
}