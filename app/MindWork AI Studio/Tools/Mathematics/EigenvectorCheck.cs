using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Checks the eigenvectors of a matrix, starting from the expressions as they were read.
/// </summary>
/// <remarks>
/// They are right and complete when the matrix makes each of them a multiple of itself, when they are independent, and when no
/// further one is: there are never more than the multiplicity says, and fewer only when the matrix minus the eigenvalue has a part whose
/// determinant is no 0.<br/><br/>
/// Call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="check">Compares two expressions.</param>
/// <param name="determinants">Checks determinants.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class EigenvectorCheck(SymbolicResultCheck check, DeterminantCheck determinants, CancellationToken token)
{
    private static readonly Entity ZERO = Entity.Number.Integer.Zero;

    /// <summary>
    /// Checks the eigenvectors of all eigenvalues. The eigenvalues themselves are left to EigenvalueCheck.
    /// </summary>
    /// <param name="spectrum">The eigenvalues.</param>
    /// <param name="spaces">The eigenvectors of each eigenvalue, in the same order.</param>
    /// <returns>What the check found.</returns>
    public SymbolicVerification AreEigenvectors(MatrixSpectrum spectrum, IReadOnlyList<Eigenspace> spaces)
    {
        var verification = SymbolicVerification.PROVED;
        for (var index = 0; index < spaces.Count && verification is not SymbolicVerification.FAILED; index++)
        {
            var space = spaces[index];
            verification = SymbolicResultCheck.Combined(verification, SymbolicResultCheck.Combined(space.Independence, this.AreComplete(space)));
            for (var column = 0; column < space.Dimension && verification is not SymbolicVerification.FAILED; column++)
                verification = SymbolicResultCheck.Combined(verification, space.Eigenvalue.Value is null
                    ? this.IsEigenvectorOfRoots(spectrum, space, column, index + 1)
                    : this.IsEigenvector(spectrum, space, column, index + 1));
        }

        return verification;
    }

    /// <summary>
    /// Whether there are no further eigenvectors.
    /// </summary>
    private SymbolicVerification AreComplete(Eigenspace space)
    {
        if (space.Bound is null)
            return SymbolicVerification.PROVED;

        // For the roots of a polynomial, the bound is a part of a matrix which nobody read, but the tool computed:
        var bound = determinants.IsOtherThanZero(space.Bound);
        return space.Eigenvalue.Value is null ? SymbolicResultCheck.Combined(bound, SymbolicVerification.PASSED) : bound;
    }

    private SymbolicVerification IsEigenvector(MatrixSpectrum spectrum, Eigenspace space, int column, int number)
    {
        var value = space.Eigenvalue.Expression;
        Entity[] vector = [..Enumerable.Range(0, space.Vectors.RowCount).Select(row => space.Vectors[row, column])];
        return this.CheckRows(vector.Length, row =>
        {
            var product = ProductAt(spectrum.Matrix, row, vector);
            var multiple = value * vector[row];
            return RootIdentity.IsProvedZero(product - multiple) ? SymbolicVerification.PROVED : check.Holds(product, multiple, NameOf(number, column), LeftNameOf(row), "the eigenvalue times its entry");
        });
    }

    /// <summary>
    /// Checks an eigenvector whose entries are polynomials of the root: A*v(x) - x*v(x) has to be a multiple of the polynomial.
    /// </summary>
    /// <remarks>
    /// The degree of v(x) is smaller than that of the polynomial, so the other factor is the coefficient of its highest possible power, with
    /// the other sign.
    /// </remarks>
    private SymbolicVerification IsEigenvectorOfRoots(MatrixSpectrum spectrum, Eigenspace space, int column, int number)
    {
        Entity[] vector = [..Enumerable.Range(0, space.Vectors.RowCount).Select(row => space.Vectors[row, column])];
        return this.CheckRows(vector.Length, row => check.Holds(ProductAt(spectrum.Matrix, row, vector), spectrum.Variable * vector[row] - space.LastCoefficients[row, column] * space.Eigenvalue.FactorAsMonic, NameOf(number, column), LeftNameOf(row), "the root times its entry"));
    }

    private SymbolicVerification CheckRows(int rowCount, Func<int, SymbolicVerification> checkRow)
    {
        var verification = SymbolicVerification.PROVED;
        for (var row = 0; row < rowCount && verification is not SymbolicVerification.FAILED; row++)
        {
            token.ThrowIfCancellationRequested();
            verification = SymbolicResultCheck.Combined(verification, checkRow(row));
        }

        return verification;
    }

    private static Entity ProductAt(MatrixOperand matrix, int row, Entity[] vector) => Enumerable.Range(0, vector.Length)
        .Where(column => !matrix[row, column].Equals(ZERO) && !vector[column].Equals(ZERO))
        .Select(column => matrix[row, column] * vector[column])
        .DefaultIfEmpty(ZERO)
        .Aggregate((sum, product) => sum + product);

    private static string NameOf(int number, int column) => $"Eigenvector {column + 1} of eigenvalue {number}";

    private static string LeftNameOf(int row) => $"row {row + 1} of the matrix multiplied by it";
}