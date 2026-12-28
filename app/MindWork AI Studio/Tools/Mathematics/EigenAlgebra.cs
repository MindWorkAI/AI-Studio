using System.Globalization;

using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;
using AngouriMath.Core;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Finds the characteristic polynomial of a matrix exactly, and what follows from it.
/// </summary>
/// <remarks>
/// The variable of the polynomial is the first unknown of the ExactRing, so that ExactMatrices computes with polynomials of it as with
/// any other entry, and sorts them by its powers. It does not count for the size of a matrix, see MatrixWorkspace.<br/><br/>
/// Nothing of what AngouriMath has for eigenvalues is used, since it leaves out how often each of them occurs, see
/// AngouriMathMatrixBehaviorTests.<br/><br/>
/// The entries come from EntryReader, and the caller makes sure that the matrix has as many rows as columns. Make one for each call of
/// a tool, and call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="domain">Whether the variables stand for real or for complex numbers. Complex ones are needed as soon as an entry is not real.</param>
/// <param name="doubtfulValues">Counts the values of the call which take many digits.</param>
/// <param name="issues">The issues of the result.</param>
/// <param name="logger">Hears about proofs which contradict the values of the expressions.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class EigenAlgebra(Domain domain, DoubtfulValues doubtfulValues, List<string> issues, ILogger logger, CancellationToken token)
{
    /// <summary>
    /// The names a polynomial may give its variable, the usual one first. When a matrix uses all of them, the variable gets a number.
    /// </summary>
    private const string VARIABLE_LETTERS = "xtsz";

    private readonly MatrixWorkspace workspace = new(domain, doubtfulValues, issues, logger, token);

    /// <summary>
    /// Computes the characteristic polynomial of a matrix, i.e., the determinant of x * I - A.
    /// </summary>
    /// <param name="rows">The rows of the matrix, as many as there are columns.</param>
    /// <returns>The polynomial, a single expression, and its variable.</returns>
    /// <exception cref="MathComputationException">The matrix or the result is too large.</exception>
    public LinearAlgebraResult CharacteristicPolynomial(IReadOnlyList<IReadOnlyList<Entity>> rows)
    {
        // The first unknown of the ring is the one whose powers come first:
        var variable = VariableFor(rows);
        var unknown = this.workspace.Arithmetic.Ring.UnknownFor(variable).Unknowns.Single();
        var matrix = this.workspace.Read(rows);
        var shifted = this.ShiftedOf(matrix, variable);
        var polynomial = this.PolynomialOf(shifted);
        var result = new MatrixOperand([this.workspace.Writer.WritePolynomial(polynomial, unknown)], ExactMatrix.Of(1, 1, (_, _) => polynomial));
        return this.workspace.ResultOf(result, LinearAlgebraShape.NUMBER, () => this.workspace.Determinants.IsCharacteristicPolynomial(shifted, variable, result.Entries[0])) with { PolynomialVariable = variable.Name };
    }

    /// <summary>
    /// The matrix minus the variable times the identity matrix, which leaves all entries next to the diagonal as they are.
    /// </summary>
    private MatrixOperand ShiftedOf(MatrixOperand matrix, Entity.Variable variable)
    {
        var fractions = this.workspace.Arithmetic.Fractions;
        var value = this.workspace.Arithmetic.Reader.Read(variable);
        return new(
            [..matrix.Entries.Select((entry, index) => index % (matrix.ColumnCount + 1) == 0 ? entry - variable : entry)],
            ExactMatrix.Of(matrix.RowCount, matrix.ColumnCount, (row, column) => row == column ? fractions.Subtract(matrix.Exact[row, column], value) : matrix.Exact[row, column]));
    }

    /// <summary>
    /// The characteristic polynomial, which begins with a positive power whatever the number of rows.
    /// </summary>
    private ExactFraction PolynomialOf(MatrixOperand shifted)
    {
        var determinant = this.workspace.Elimination.DeterminantOf(shifted.Exact);
        return shifted.RowCount % 2 == 0 ? determinant : determinant with { Numerator = determinant.Numerator.Negated() };
    }

    private static Entity.Variable VariableFor(IReadOnlyList<IReadOnlyList<Entity>> rows)
    {
        HashSet<string> used = [..rows.SelectMany(row => row).SelectMany(MathVariables.FreeIn).Select(variable => variable.Name)];
        var names = VARIABLE_LETTERS.Select(letter => letter.ToString()).Concat(Enumerable.Range(1, used.Count + 1).Select(number => string.Create(CultureInfo.InvariantCulture, $"{VARIABLE_LETTERS[0]}_{number}")));
        return MathS.Var(names.First(name => !used.Contains(name)));
    }
}