using System.Globalization;

using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;
using AngouriMath.Core;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Finds the characteristic polynomial, the eigenvalues, and the eigenvectors of a matrix, exactly.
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

    private static readonly MatrixOperand NO_ENTRIES = new([], ExactMatrix.Of(0, 1, (_, _) => ExactFraction.ZERO));

    private readonly MatrixWorkspace workspace = new(domain, doubtfulValues, issues, logger, token);

    /// <summary>
    /// Computes the characteristic polynomial of a matrix, i.e., the determinant of x * I - A.
    /// </summary>
    /// <param name="rows">The rows of the matrix, as many as there are columns.</param>
    /// <returns>The polynomial, a single expression, and its variable.</returns>
    /// <exception cref="MathComputationException">The matrix or the result is too large.</exception>
    public LinearAlgebraResult CharacteristicPolynomial(IReadOnlyList<IReadOnlyList<Entity>> rows)
    {
        var variable = VariableFor(rows);
        var unknown = this.RegisterFirst(variable);
        var shifted = this.ShiftedOf(this.workspace.Read(rows), variable);
        var polynomial = this.PolynomialOf(shifted);
        var result = new MatrixOperand([this.workspace.Writer.WritePolynomial(polynomial, unknown)], ExactMatrix.Of(1, 1, (_, _) => polynomial));
        return this.workspace.ResultOf(result, LinearAlgebraShape.NUMBER, () => this.workspace.Determinants.IsCharacteristicPolynomial(shifted, variable, result.Entries[0])) with { PolynomialVariable = variable.Name };
    }

    /// <summary>
    /// Finds the eigenvalues of a matrix, and how often each of them is a root of its characteristic polynomial.
    /// </summary>
    /// <param name="rows">The rows of the matrix, as many as there are columns.</param>
    /// <returns>The eigenvalues. There is no other value.</returns>
    /// <exception cref="MathComputationException">The matrix or the result is too large, or nothing decides whether two eigenvalues are the same.</exception>
    public LinearAlgebraResult Eigenvalues(IReadOnlyList<IReadOnlyList<Entity>> rows)
    {
        var spectrum = this.SpectrumOf(rows);
        if (CanCoincide(spectrum))
            issues.Add("For some values of the variables, different eigenvalues can become the same one, whose multiplicity is then the sum of theirs.");

        var result = this.Describe(spectrum, this.RootsOf(spectrum), []);
        return result with { Verification = this.workspace.Eigenvalues.AreEigenvalues(spectrum) };
    }

    /// <summary>
    /// Finds the eigenvalues of a matrix, and as many independent eigenvectors for each of them as there are.
    /// </summary>
    /// <param name="rows">The rows of the matrix, as many as there are columns.</param>
    /// <returns>The eigenvalues with their eigenvectors. There is no other value.</returns>
    /// <exception cref="MathComputationException">The matrix or the result is too large, or nothing decides whether two eigenvalues are the same, or how many eigenvectors there are.</exception>
    public LinearAlgebraResult Eigenvectors(IReadOnlyList<IReadOnlyList<Entity>> rows)
    {
        var spectrum = this.SpectrumOf(rows);
        var finder = new EigenspaceFinder(this.workspace, spectrum, token);
        Eigenspace[] spaces = [..spectrum.Eigenvalues.Select(finder.Of)];
        if (CanCoincide(spectrum))
            issues.Add("For some values of the variables, different eigenvalues can become the same one. Its multiplicity is then the sum of theirs, but neither its eigenvectors nor whether the matrix is diagonalizable follow from this result.");

        if (spaces.Any(space => space.NonZeroValues.Any(this.workspace.Arithmetic.DependsOnVariables)))
            issues.Add("For values which violate the condition, an eigenvector can be 0, or there can be further ones.");

        var roots = this.RootsOf(spectrum);
        var writer = new EigenvectorWriter(this.workspace, spectrum.Unknown, token);
        var vectors = writer.Write(spaces, roots);
        var result = this.Describe(spectrum, roots, spaces.SelectMany(space => space.NonZeroValues));
        return result with
        {
            Eigenvalues = [..result.Eigenvalues!.Select((eigenvalue, index) => eigenvalue with { Vectors = vectors[index] })],
            Digits = Math.Min(result.Digits, writer.Digits),
            IsDiagonalizable = spaces.All(space => space.Dimension == space.Eigenvalue.Factor.Multiplicity),
            Verification = SymbolicResultCheck.Combined(this.workspace.Eigenvalues.AreEigenvalues(spectrum), this.workspace.Eigenvectors.AreEigenvectors(spectrum, spaces)),
        };
    }

    /// <summary>
    /// Whether there are several eigenvalues, some of which depend on the variables of the matrix.
    /// </summary>
    private static bool CanCoincide(MatrixSpectrum spectrum) => (spectrum.Eigenvalues.Count > 1 || spectrum.Eigenvalues[0].Value is null) && spectrum.Eigenvalues.Any(eigenvalue => HasVariables(eigenvalue, spectrum));

    private static bool HasVariables(ExactEigenvalue eigenvalue, MatrixSpectrum spectrum) => MathVariables.FreeIn(eigenvalue.Expression).Any(variable => variable != spectrum.Variable);

    private MatrixSpectrum SpectrumOf(IReadOnlyList<IReadOnlyList<Entity>> rows)
    {
        var variable = VariableFor(rows);
        var unknown = this.RegisterFirst(variable);
        var matrix = this.workspace.Read(rows);
        var shifted = this.ShiftedOf(matrix, variable);
        var blocks = BlockStructure.BlocksOf(matrix.Exact);
        ExactFraction[] polynomials = [..blocks.Select(block => this.PolynomialOf(shifted.Part(block, block)))];
        var digits = polynomials.Sum(polynomial => polynomial.Numerator.Digits);
        if (digits > MathLimits.MAX_RESULT_LENGTH)
            throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"The characteristic polynomial of the matrix has about {digits:N0} digits, but the tool looks for the eigenvalues of polynomials with at most {MathLimits.MAX_RESULT_LENGTH:N0}."));

        var factors = new PolynomialFactors(this.workspace, unknown, token).Of(polynomials.Select(polynomial => polynomial.Numerator));
        return new(matrix, shifted, variable, unknown, blocks, [..polynomials.Select(polynomial => polynomial.Numerator)], [..polynomials.Select(polynomial => this.workspace.Writer.WritePolynomial(polynomial, unknown))], this.EigenvaluesOf(factors, unknown));
    }

    /// <summary>
    /// The eigenvalues in the order of the result: numbers by their size, and what only a polynomial describes at the end.
    /// </summary>
    private IReadOnlyList<ExactEigenvalue> EigenvaluesOf(IReadOnlyList<PolynomialFactor> factors, int unknown)
    {
        var writer = this.workspace.Writer;
        var roots = this.RootsFor(unknown);
        var values = new List<ExactEigenvalue>();
        var polynomials = new List<ExactEigenvalue>();
        foreach (var factor in factors)
        {
            var monic = writer.WritePolynomial(new(factor.Polynomial, factor.Polynomial.CoefficientsOf(unknown)[^1]), unknown);
            if (roots.ValuesOf(factor.Polynomial) is { } found)
                values.AddRange(found.Select(value => new ExactEigenvalue(factor, value, writer.Write(ExactMatrix.Of(1, 1, (_, _) => value)).Entries[0], monic)));
            else
                polynomials.Add(new(factor, null, writer.WritePolynomial(ExactFraction.Of(factor.Polynomial), unknown), monic));
        }

        return [..values.Any(value => MathVariables.HasAny(value.Expression)) ? values : PolynomialRoots.Sort(values, value => value.Expression), ..polynomials];
    }

    /// <summary>
    /// Writes the eigenvalues with their decimals.
    /// </summary>
    /// <param name="spectrum">The eigenvalues.</param>
    /// <param name="roots">The numbers of each eigenvalue which only a polynomial describes, see RootsOf.</param>
    /// <param name="nonZeroValues">What must not be 0 for the result to hold, besides the divisors of the matrix.</param>
    private LinearAlgebraResult Describe(MatrixSpectrum spectrum, IReadOnlyList<IReadOnlyList<Entity.Number.Complex>> roots, IEnumerable<ExactPolynomial> nonZeroValues)
    {
        var eigenvalues = spectrum.Eigenvalues;
        int[] irrational = [..Enumerable.Range(0, eigenvalues.Count).Where(index => eigenvalues[index].Value is not null && !MathVariables.HasAny(eigenvalues[index].Expression) && ResultDecimals.TellsMoreThan(eigenvalues[index].Expression))];
        var decimals = irrational.Length == 0 ? new([], [], ResultDecimals.DIGITS) : this.workspace.Writer.DecimalsOf([..irrational.Select(index => eigenvalues[index].Expression)], position => NameOf(irrational[position]));
        var described = new List<Eigenvalue>();
        for (var index = 0; index < eigenvalues.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var eigenvalue = eigenvalues[index];
            var position = Array.IndexOf(irrational, index);
            described.Add(new(MathFormatting.ToText(eigenvalue.Expression, NameOf(index)), MathFormatting.ToLatex(eigenvalue.Expression, NameOf(index)), eigenvalue.Value is null, eigenvalue.Factor.Multiplicity)
            {
                Decimals = eigenvalue.Value is null ? [..roots[index].Select(number => MathFormatting.FormatNumber(number, ResultDecimals.DIGITS))] : position >= 0 && position < decimals.Texts.Count ? [decimals.Texts[position]] : [],
            });
        }

        return this.workspace.Writer.Draft(NO_ENTRIES, LinearAlgebraShape.NONE, [..this.workspace.Arithmetic.Reader.Divisors, ..nonZeroValues]) with
        {
            Eigenvalues = described,
            Digits = decimals.Digits,
            IsComplete = described.All(eigenvalue => !eigenvalue.IsRootOf || eigenvalue.Decimals.Count > 0),
            PolynomialVariable = described.Any(eigenvalue => eigenvalue.IsRootOf) ? spectrum.Variable.Name : null,
        };
    }

    private static string NameOf(int index) => $"Eigenvalue {index + 1}";

    /// <summary>
    /// The numbers of each eigenvalue which only a polynomial describes; none for any other, and none when the issues say why.
    /// </summary>
    private IReadOnlyList<IReadOnlyList<Entity.Number.Complex>> RootsOf(MatrixSpectrum spectrum) => [..spectrum.Eigenvalues.Select((eigenvalue, index) => eigenvalue.Value is null ? this.RootsOf(eigenvalue, spectrum, NameOf(index)) : [])];

    private IReadOnlyList<Entity.Number.Complex> RootsOf(ExactEigenvalue eigenvalue, MatrixSpectrum spectrum, string name)
    {
        if (HasVariables(eigenvalue, spectrum))
        {
            issues.Add($"{name}: the polynomial has variables, so there are neither values nor decimals for its roots.");
            return [];
        }

        if (this.RootsFor(spectrum.Unknown).NumbersFor(eigenvalue.Factor.Polynomial, eigenvalue.Expression, spectrum.Variable) is { } numbers)
            return numbers;

        issues.Add($"{name}: the tool knows no formula for the roots of the polynomial, so there are neither values nor decimals for them.");
        return [];
    }

    private PolynomialRoots RootsFor(int unknown) => new(this.workspace.Arithmetic, unknown, logger, token);

    /// <summary>
    /// Makes the variable the first unknown of the ring, whose powers come first when a value is written.
    /// </summary>
    private int RegisterFirst(Entity.Variable variable) => this.workspace.Arithmetic.Ring.UnknownFor(variable).Unknowns.Single();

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