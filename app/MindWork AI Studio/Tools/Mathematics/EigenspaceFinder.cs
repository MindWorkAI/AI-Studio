using System.Numerics;

using AIStudio.Tools.Mathematics.ExactMatrices;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Finds the eigenvectors of a matrix whose eigenvalues are known.
/// </summary>
/// <remarks>
/// An eigenvalue which occurs once has a single eigenvector. The other factors of the characteristic polynomial, with the matrix in
/// place of their variable, turn nearly any vector into it. That takes a few products of the matrix with a vector, and no pivot, so
/// there is hardly ever a condition. An eigenvalue which occurs several times needs an elimination, since the number of its eigenvectors
/// is not known.<br/><br/>
/// The roots of a polynomial get their eigenvectors all at once, as polynomials of the root, see MatrixPolynomials. That is exact,
/// although there may be no formula for the roots, and far shorter than with one.<br/><br/>
/// Make one for each call of a tool, and call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="workspace">What the call computes with.</param>
/// <param name="spectrum">The eigenvalues of the matrix.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class EigenspaceFinder(MatrixWorkspace workspace, MatrixSpectrum spectrum, CancellationToken token)
{
    /// <summary>
    /// The largest block for which the shortest one of all eigenvectors found is taken. For a larger one, the first vector without a condition is good enough.
    /// </summary>
    private const int MAX_COMPARED_ROWS = 5;

    /// <summary>
    /// How often the sum of the entries of a vector is tried with other factors, when no single entry says whether a root makes the vector 0.
    /// </summary>
    private const int MAX_SUMS = 3;

    private readonly ExactArithmetic arithmetic = workspace.Arithmetic;

    private readonly ExactMatrix matrix = spectrum.Matrix.Exact;

    private readonly UnivariatePolynomials polynomials = new(workspace.Arithmetic, spectrum.Unknown);

    private readonly MatrixPolynomials matrixPolynomials = new(workspace.Arithmetic, spectrum.Unknown);

    private readonly CommonRootTest commonRootTest = new(workspace, spectrum.Unknown);

    /// <summary>
    /// Finds the eigenvectors of an eigenvalue.
    /// </summary>
    /// <param name="eigenvalue">The eigenvalue, or the roots of a polynomial.</param>
    /// <returns>As many independent eigenvectors as there are, without fractions.</returns>
    /// <exception cref="MathComputationException">The result is too large, or nothing decides how many eigenvectors there are.</exception>
    public Eigenspace Of(ExactEigenvalue eigenvalue)
    {
        if (eigenvalue.Factor.Multiplicity == 1)
            return this.WithSingleVector(eigenvalue);

        return eigenvalue.Value is { } value ? this.OfRepeatedValue(eigenvalue, value) : this.OfRepeatedRoots(eigenvalue);
    }

    /// <summary>
    /// Finds the eigenvector of an eigenvalue which occurs once.
    /// </summary>
    private Eigenspace WithSingleVector(ExactEigenvalue eigenvalue)
    {
        Eigenspace? best = null;
        var bestCost = double.PositiveInfinity;
        foreach (var vector in this.SingleVectorsOf(eigenvalue))
        {
            token.ThrowIfCancellationRequested();
            var anchor = this.SimplestEntryOf(vector);
            var shortened = this.WithoutFractions(vector, anchor);
            if (this.IndependenceOf(eigenvalue, shortened, [anchor]) is not { } independence)
                continue;

            var isConditional = this.arithmetic.DependsOnVariables(independence.NonZeroValue);
            var cost = shortened.Entries.Sum(entry => entry.Numerator.Digits) + (isConditional ? MathLimits.MAX_RESULT_LENGTH + independence.NonZeroValue.Digits : 0);
            if (cost < bestCost)
            {
                bestCost = cost;
                best = new(eigenvalue, workspace.Writer.Write(shortened), independence.Verification, [independence.NonZeroValue]) { LastCoefficients = this.LastCoefficientsOf(eigenvalue, shortened) };
            }

            if (!isConditional && this.matrix.RowCount > MAX_COMPARED_ROWS)
                break;
        }

        return best ?? throw this.Undecided(eigenvalue);
    }

    /// <summary>
    /// The eigenvectors which come out of the rows of a block. All of them are multiples of each other.
    /// </summary>
    private IEnumerable<ExactMatrix> SingleVectorsOf(ExactEigenvalue eigenvalue)
    {
        var factor = eigenvalue.Factor.Polynomial;
        var root = eigenvalue.Value ?? this.arithmetic.Reader.Read(spectrum.Variable);
        foreach (var block in Enumerable.Range(0, spectrum.Blocks.Count).Where(index => spectrum.Blocks.Count == 1 || !IsCertain(this.commonRootTest.HaveNone(factor, spectrum.BlockNumerators[index]))))
        {
            // The rows and columns of all other blocks have nothing to do with the eigenvector:
            var rows = BlockStructure.RowsReachedFrom(this.matrix, spectrum.Blocks[block]);
            var part = this.matrix.Part(rows, rows);
            var others = Enumerable.Range(0, spectrum.Blocks.Count)
                .Where(index => index != block && rows.Contains(spectrum.Blocks[index][0]))
                .Select(index => spectrum.BlockNumerators[index])
                .Append(this.polynomials.QuotientOf(spectrum.BlockNumerators[block], factor))
                .Where(polynomial => this.polynomials.DegreeOf(polynomial) > 0)
                .ToArray();

            // Each row of the block alone, and all of them together, when a root makes 0 of each one:
            IEnumerable<ExactMatrix> starts =
            [
                ..spectrum.Blocks[block].Select(start => ExactMatrix.Of(rows.Length, 1, (row, _) => rows[row] == start ? ExactFraction.ONE : ExactFraction.ZERO)),
                ExactMatrix.Of(rows.Length, 1, (row, _) => spectrum.Blocks[block].Contains(rows[row]) ? ExactFraction.Of(row * row + 1) : ExactFraction.ZERO)
            ];

            foreach (var start in starts)
            {
                var vector = start;
                foreach (var other in others)
                    vector = this.Shortened(this.matrixPolynomials.Apply(other, part, vector));

                vector = this.WithRealZeros(this.matrixPolynomials.EigenvectorOf(factor, part, vector, root));
                if (vector.Entries.Any(entry => !entry.IsZero))
                    yield return ExactMatrix.Of(this.matrix.RowCount, 1, (row, _) => Array.IndexOf(rows, row) is var position and >= 0 ? vector[position, 0] : ExactFraction.ZERO);
            }
        }
    }

    /// <summary>
    /// Finds the eigenvectors of an eigenvalue which occurs several times: the null space of A - x * I.
    /// </summary>
    private Eigenspace OfRepeatedValue(ExactEigenvalue eigenvalue, ExactFraction value)
    {
        var size = this.matrix.RowCount;
        var shifted = new MatrixOperand(
            [..spectrum.Matrix.Entries.Select((entry, index) => index % (size + 1) == 0 ? entry - eigenvalue.Expression : entry)],
            ExactMatrix.Of(size, size, (row, column) => row == column ? this.arithmetic.Cancellation.Cancel(this.arithmetic.Fractions.Subtract(this.matrix[row, column], value)) : this.matrix[row, column]));

        var reduced = workspace.Elimination.Reduce(shifted.Exact, size);
        var pivot = workspace.Writer.Simplify(reduced.Denominator);
        int[] others = [..Enumerable.Range(0, size).Except(reduced.PivotColumns)];
        var vectors = this.WithoutFractions(workspace.Elimination.NullSpaceOf(workspace.Elimination.Divide(reduced, pivot, size), reduced.PivotColumns), others);
        var independence = this.IndependenceOf(eigenvalue, vectors, others) ?? throw this.Undecided(eigenvalue);
        return new(eigenvalue, workspace.Writer.Write(vectors), independence.Verification, [pivot.Numerator, independence.NonZeroValue])
        {
            Bound = others.Length < eigenvalue.Factor.Multiplicity ? shifted.Part(reduced.PivotRows, reduced.PivotColumns) : null,
        };
    }

    /// <summary>
    /// Finds the eigenvectors of the roots of a polynomial p which all occur several times.
    /// </summary>
    /// <remarks>
    /// The null space of p(A) holds the eigenvectors of all roots together. When p has no factors, each root has as many of them as any
    /// other. Otherwise, only the smallest and the largest possible number say how they are divided among the roots.
    /// </remarks>
    private Eigenspace OfRepeatedRoots(ExactEigenvalue eigenvalue)
    {
        var size = this.matrix.RowCount;
        var factor = eigenvalue.Factor.Polynomial;
        var degree = this.polynomials.DegreeOf(factor);
        var value = this.matrixPolynomials.Apply(factor, this.matrix, ExactMatrix.Identity(size));
        var reduced = workspace.Elimination.Reduce(value, size);
        var pivot = workspace.Writer.Simplify(reduced.Denominator);
        var basis = workspace.Elimination.NullSpaceOf(workspace.Elimination.Divide(reduced, pivot, size), reduced.PivotColumns);
        var dimension = Math.DivRem(basis.ColumnCount, degree, out var remainder);
        if (dimension == 0 || remainder != 0 || !(eigenvalue.Factor.IsIrreducible || dimension == 1 || dimension == eigenvalue.Factor.Multiplicity))
            throw this.Undecided(eigenvalue);

        var root = this.arithmetic.Reader.Read(spectrum.Variable);
        ExactMatrix[] vectors =
        [
            ..this.GeneratorsOf(basis, dimension, degree)
                .Select(generator => this.WithRealZeros(this.matrixPolynomials.EigenvectorOf(factor, this.matrix, generator, root)))
                .Select(vector => this.WithoutFractions(vector, this.SimplestEntryOf(vector)))
        ];

        var all = vectors.Aggregate((left, right) => left.With(right));
        var independence = this.IndependenceOf(eigenvalue, all, []) ?? throw this.Undecided(eigenvalue);
        return new(eigenvalue, workspace.Writer.Write(all), independence.Verification, [pivot.Numerator, independence.NonZeroValue])
        {
            LastCoefficients = this.LastCoefficientsOf(eigenvalue, all),
            Bound = dimension < eigenvalue.Factor.Multiplicity ? workspace.Writer.Write(value.Part(reduced.PivotRows, reduced.PivotColumns)) : null,
        };
    }

    /// <summary>
    /// Picks vectors which lead to different eigenvectors: none of them comes out of the others by multiplying with the matrix and adding up.
    /// </summary>
    private List<ExactMatrix> GeneratorsOf(ExactMatrix basis, int count, int degree)
    {
        int[] rows = [..Enumerable.Range(0, basis.RowCount)];
        var generators = new List<ExactMatrix>();
        var span = ExactMatrix.Of(basis.RowCount, 0, (_, _) => ExactFraction.ZERO);
        for (var column = 0; column < basis.ColumnCount && generators.Count < count; column++)
        {
            var vector = this.Shortened(basis.Part(rows, [column]));
            if (span.ColumnCount > 0 && workspace.Elimination.FindRank(span.With(vector)).Rank == span.ColumnCount)
                continue;

            generators.Add(vector);
            for (var exponent = 0; exponent < degree && generators.Count < count; exponent++)
            {
                span = span.With(vector);
                vector = workspace.Matrices.Multiply(this.matrix, vector);
            }
        }

        return generators;
    }

    /// <summary>
    /// Checks that some vectors are independent, for a value as well as for each of the roots of a polynomial.
    /// </summary>
    /// <param name="eigenvalue">The eigenvalue, or the roots.</param>
    /// <param name="vectors">The vectors, one in each column.</param>
    /// <param name="rows">The rows whose determinant is no 0, as far as they are known.</param>
    /// <returns>Why they are, or null when it stays open.</returns>
    private VectorIndependence? IndependenceOf(ExactEigenvalue eigenvalue, ExactMatrix vectors, IReadOnlyList<int> rows)
    {
        if (eigenvalue.Value is not null)
        {
            var square = vectors.Part(rows, [..Enumerable.Range(0, vectors.ColumnCount)]);
            return new(workspace.Determinants.IsOtherThanZero(workspace.Writer.Write(square)), workspace.Elimination.DeterminantOf(square).Numerator);
        }

        var factor = eigenvalue.Factor.Polynomial;
        VectorIndependence? conditional = null;
        foreach (var determinant in this.DeterminantsOf(vectors))
        {
            token.ThrowIfCancellationRequested();
            if (this.arithmetic.ZeroTest.IsZero(determinant))
                continue;

            // Without the unknown, there is no root which could make it 0:
            var hasUnknown = this.polynomials.DegreeOf(determinant) > 0;
            var verification = hasUnknown ? this.commonRootTest.HaveNone(determinant, factor) : SymbolicVerification.PROVED;
            if (!IsCertain(verification))
                continue;

            if (!this.DependsOnOtherVariables(determinant) && (!hasUnknown || !this.DependsOnOtherVariables(factor)))
                return new(verification, ExactPolynomial.ONE);

            // For some values of the variables, there may be a common root all the same:
            conditional ??= new(verification, hasUnknown ? workspace.Elimination.DeterminantOf(this.polynomials.SylvesterMatrixOf(determinant, factor)).Numerator : determinant);
        }

        return conditional;
    }

    /// <summary>
    /// Determinants which show that vectors are independent when one of them is no 0. For a single vector, these are its entries.
    /// </summary>
    private IEnumerable<ExactPolynomial> DeterminantsOf(ExactMatrix vectors)
    {
        int[] columns = [..Enumerable.Range(0, vectors.ColumnCount)];
        if (vectors.ColumnCount == 1)
            foreach (var row in this.EntriesBySimplicity(vectors))
                yield return vectors[row, 0].Numerator;
        else
            yield return workspace.Elimination.DeterminantOf(vectors.Part(workspace.Elimination.FindRank(vectors).PivotRows, columns)).Numerator;

        // A root of one entry after the other, but not of all of them, is hardly ever one of their sum:
        for (var number = 1; number <= MAX_SUMS; number++)
        {
            var shift = number;
            var factors = ExactMatrix.Of(vectors.ColumnCount, vectors.RowCount, (row, column) => ExactFraction.Of((column + shift) * (column + shift) % (7 + 4 * row) + 1));
            yield return workspace.Elimination.DeterminantOf(workspace.Matrices.Multiply(factors, vectors)).Numerator;
        }
    }

    private bool DependsOnOtherVariables(ExactPolynomial value) => value.CoefficientsOf(spectrum.Unknown).Any(this.arithmetic.DependsOnVariables);

    private int SimplestEntryOf(ExactMatrix vector) => this.EntriesBySimplicity(vector).First();

    /// <summary>
    /// The rows of all entries other than 0. A number comes first, since no condition is needed for it.
    /// </summary>
    private IEnumerable<int> EntriesBySimplicity(ExactMatrix vector) => Enumerable.Range(0, vector.RowCount)
        .Where(row => !vector[row, 0].IsZero)
        .OrderBy(row => this.polynomials.DegreeOf(vector[row, 0].Numerator))
        .ThenBy(row => this.DependsOnOtherVariables(vector[row, 0].Numerator))
        .ThenBy(row => vector[row, 0].HasUnknowns || vector[row, 0].Numerator.HasRoots)
        .ThenBy(row => vector[row, 0].Numerator.Terms.Count)
        .ThenByDescending(row => row);

    /// <summary>
    /// Replaces entries which have the value 0, although they are written with terms, such as cos(t)^2 + sin(t)^2 - 1.
    /// </summary>
    private ExactMatrix WithRealZeros(ExactMatrix vector) => ExactMatrix.Of(vector.RowCount, vector.ColumnCount, (row, column) => this.arithmetic.ZeroTest.IsZero(vector[row, column].Numerator) ? ExactFraction.ZERO : vector[row, column]);

    /// <summary>
    /// Multiplies each vector by what makes its entries short and free of fractions.
    /// </summary>
    /// <remarks>
    /// One entry becomes 1 before, so that no factor which all of them have in common is left.
    /// </remarks>
    /// <param name="vectors">The vectors, one in each column.</param>
    /// <param name="anchors">The row of the entry which becomes 1, for each vector. With the unknown, its first coefficient does.</param>
    private ExactMatrix WithoutFractions(ExactMatrix vectors, params IReadOnlyList<int> anchors)
    {
        int[] rows = [..Enumerable.Range(0, vectors.RowCount)];
        return anchors.Select((anchor, column) =>
        {
            var entry = vectors[anchor, column];
            var first = entry with { Numerator = entry.Numerator.CoefficientsOf(spectrum.Unknown)[^1] };
            ExactFraction[] entries = [..rows.Select(row => this.arithmetic.Cancellation.Cancel(this.arithmetic.Fractions.Divide(vectors[row, column], first)))];
            var denominator = this.arithmetic.Fractions.CommonDenominatorOf(entries);
            return ExactMatrix.Of(rows.Length, 1, (row, _) => ExactFraction.Of(this.arithmetic.Fractions.NumeratorOver(entries[row], denominator)));
        }).Aggregate((left, right) => left.With(right));
    }

    /// <summary>
    /// Removes the integer factor which all entries of a vector have in common, and their denominators.
    /// </summary>
    private ExactMatrix Shortened(ExactMatrix vector)
    {
        var denominator = this.arithmetic.Fractions.CommonDenominatorOf(vector.Entries);
        ExactPolynomial[] numerators = [..vector.Entries.Select(entry => this.arithmetic.Fractions.NumeratorOver(entry, denominator))];
        var content = numerators.Aggregate(BigInteger.Zero, (all, numerator) => BigInteger.GreatestCommonDivisor(all, numerator.Content));
        return content.IsZero ? vector : ExactMatrix.Of(vector.RowCount, 1, (row, _) => ExactFraction.Of(numerators[row].WithoutFactor(content, ExactMonomial.ONE)));
    }

    private MatrixOperand LastCoefficientsOf(ExactEigenvalue eigenvalue, ExactMatrix vectors)
    {
        var exponent = this.polynomials.DegreeOf(eigenvalue.Factor.Polynomial) - 1;
        return workspace.Writer.Write(ExactMatrix.Of(vectors.RowCount, vectors.ColumnCount, (row, column) =>
            vectors[row, column].Numerator.CoefficientsOf(spectrum.Unknown) is var coefficients && coefficients.Count > exponent ? ExactFraction.Of(coefficients[exponent]) : ExactFraction.ZERO));
    }

    private static bool IsCertain(SymbolicVerification verification) => verification is SymbolicVerification.PROVED or SymbolicVerification.PASSED;

    private MathComputationException Undecided(ExactEigenvalue eigenvalue)
    {
        var name = MathFormatting.ToText(eigenvalue.Expression, "An eigenvalue");
        return new(eigenvalue.Value is null
            ? $"The tool cannot decide how many eigenvectors belong to each root of the polynomial {name}, which is a factor of the characteristic polynomial."
            : $"The tool cannot decide how many eigenvectors belong to the eigenvalue {name}.");
    }
}