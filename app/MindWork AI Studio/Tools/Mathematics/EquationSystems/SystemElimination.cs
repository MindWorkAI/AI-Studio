using System.Numerics;

using AIStudio.Tools.Mathematics.ExactMatrices;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// Combines polynomial equations into others which are easier to solve, without knowing any solution.
/// </summary>
/// <remarks>
/// The products of an equation with x, y, x*y, and so on follow from it. Written as the rows of a matrix with one column for each product
/// of powers, an elimination combines them: a row which is left with the last column only says 1 = 0, so there is no solution, and one
/// with linear terms only gives the value of an unknown.<br/><br/>
/// Once there is a row for each product of some degree, all higher powers can be written with the few products which have none. The
/// powers of x are then vectors with as many entries, so one of them depends on those before. This is a polynomial of x alone, and it is
/// not larger than it has to be. In most cases, the other unknowns are combinations of the powers of x, too.<br/><br/>
/// All of this only ever adds up multiples of the equations, so no solution is lost. Whether everything found this way is a solution is
/// left to the caller.<br/><br/>
/// Call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="workspace">What the call computes with.</param>
/// <param name="unknowns">The positions of the unknowns in the ring.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class SystemElimination(MatrixWorkspace workspace, IReadOnlyList<int> unknowns, CancellationToken token)
{
    private static readonly IReadOnlyDictionary<int, ExactFraction> NO_VALUES = new Dictionary<int, ExactFraction>();

    private readonly ExactArithmetic arithmetic = workspace.Arithmetic;

    /// <summary>
    /// Looks for equations which are easier to solve.
    /// </summary>
    /// <param name="equations">The polynomials, each of which has at least one of the unknowns.</param>
    /// <returns>The consequences, or null when there are none up to the degrees and sizes which are tried.</returns>
    /// <exception cref="MathComputationException">The numbers get too long, or the work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public SystemConsequences? FindConsequences(IReadOnlyList<ExactPolynomial> equations)
    {
        IReadOnlyDictionary<ExactMonomial, ExactPolynomial>[] coefficients = [..equations.Select(equation => equation.CoefficientsBy(position => unknowns.Contains(position)))];
        int[] degrees = [..coefficients.Select(equation => equation.Keys.Max(monomial => monomial.Degree))];

        // Macaulay: when there are finitely many solutions, and none at infinity, this degree is enough. A little more helps with the latter.
        // Without enough equations, only a contradiction can be found, which shows early:
        var lastDegree = equations.Count < unknowns.Count ? degrees.Max() + 1 : degrees.OrderDescending().Take(unknowns.Count).Sum(degree => degree - 1) + 2;
        for (var degree = degrees.Max(); degree <= lastDegree && this.MonomialCountOf(degree) <= MathLimits.MAX_SYSTEM_MATRIX_SIZE; degree++)
        {
            token.ThrowIfCancellationRequested();
            if (this.FindConsequences(coefficients, degrees, degree) is { } consequences)
                return consequences;
        }

        return null;
    }

    /// <summary>
    /// How many products of powers there are up to a degree.
    /// </summary>
    private BigInteger MonomialCountOf(int degree) => Enumerable.Range(1, unknowns.Count).Aggregate(BigInteger.One, (count, number) => count * (degree + number) / number);

    private SystemConsequences? FindConsequences(IReadOnlyDictionary<ExactMonomial, ExactPolynomial>[] coefficients, int[] degrees, int degree)
    {
        ExactMonomial[] monomials = [..this.MonomialsUpTo(degree).OrderByDescending(monomial => monomial.Degree).ThenByDescending(monomial => monomial)];
        var columns = monomials.Select(KeyValuePair.Create).ToDictionary();
        Dictionary<int, ExactPolynomial>[] rows =
        [
            ..coefficients.SelectMany((equation, index) => this.MonomialsUpTo(degree - degrees[index])
                .Select(factor => equation.ToDictionary(term => columns[term.Key.Times(factor)], term => term.Value)))
        ];

        var reduced = workspace.Elimination.Reduce(ExactMatrix.Of(rows.Length, monomials.Length, (row, column) => rows[row].TryGetValue(column, out var value) ? ExactFraction.Of(value) : ExactFraction.ZERO), monomials.Length);
        if (reduced.PivotColumns[^1] == monomials.Length - 1)
            return new([ExactPolynomial.ONE], NO_VALUES, [reduced.Denominator]);

        int[] linear = [..Enumerable.Range(0, reduced.Rank).Where(row => monomials[reduced.PivotColumns[row]].Degree == 1)];
        if (linear.Length > 0)
            return new([..linear.Select(row => this.Combine(reduced.Numerators[row], monomials, reduced.PivotColumns[row]))], NO_VALUES, [reduced.Denominator]);

        for (var bound = 2; bound <= degree; bound++)
            if (monomials.Index().Where(pair => pair.Item.Degree == bound).All(pair => reduced.PivotColumns.Contains(pair.Index)))
                return this.FindPolynomials(reduced, monomials, [..monomials.Index().Where(pair => pair.Item.Degree < bound && !reduced.PivotColumns.Contains(pair.Index)).Select(pair => pair.Index)]);

        return null;
    }

    /// <summary>
    /// Finds a polynomial for each unknown, and stops at the first one which the others can be expressed by.
    /// </summary>
    /// <param name="reduced">The reduced equations.</param>
    /// <param name="monomials">The product which each column stands for.</param>
    /// <param name="basis">The columns without a pivot which are enough to write any other product.</param>
    private SystemConsequences FindPolynomials(ReducedMatrix reduced, ExactMonomial[] monomials, int[] basis)
    {
        var columns = monomials.Select(KeyValuePair.Create).ToDictionary();
        var steps = reduced.PivotColumns.Select(KeyValuePair.Create).ToDictionary();
        var fractions = this.arithmetic.Fractions;
        var polynomials = new List<ExactPolynomial>();
        var nonZeroValues = new List<ExactPolynomial> { reduced.Denominator };
        foreach (var main in unknowns)
        {
            token.ThrowIfCancellationRequested();
            ExactFraction[][] products = [..basis.Select(column => VectorOf(monomials[column].Times(ExactMonomial.PowerOf(main))))];
            var powers = new List<ExactFraction[]> { VectorOf(ExactMonomial.ONE) };
            for (var exponent = 1; exponent <= basis.Length; exponent++)
                powers.Add([..Enumerable.Range(0, basis.Length).Select(entry => products.Zip(powers[^1]).Aggregate(ExactFraction.ZERO, (sum, pair) => fractions.Add(sum, fractions.Multiply(pair.First[entry], pair.Second))))]);

            int[] others = [..unknowns.Where(unknown => unknown != main)];
            ExactFraction[][] vectors = [..powers, ..others.Select(unknown => VectorOf(ExactMonomial.PowerOf(unknown)))];
            var combined = workspace.Elimination.Reduce(ExactMatrix.Of(basis.Length, vectors.Length, (row, column) => vectors[column][row]), powers.Count);
            nonZeroValues.Add(combined.Denominator);

            // The first power without a pivot is a combination of those before:
            var degree = combined.Rank;
            var polynomial = this.arithmetic.Ring.Add(this.PolynomialOf(combined, degree, main).Negated(), this.arithmetic.Ring.Multiply(combined.Denominator, PowerOf(main, degree)));
            if (Enumerable.Range(powers.Count, others.Length).All(column => combined.Numerators.Skip(degree).All(row => this.arithmetic.ZeroTest.IsZero(row[column]))))
                return new([polynomial], others.Index().ToDictionary(pair => pair.Item, pair => fractions.Of(this.PolynomialOf(combined, powers.Count + pair.Index, main), combined.Denominator)), [reduced.Denominator, combined.Denominator]);

            polynomials.Add(polynomial);
        }

        return new(polynomials, NO_VALUES, nonZeroValues);

        // What a product is with those of the basis only:
        ExactFraction[] VectorOf(ExactMonomial monomial)
        {
            var column = columns[monomial];
            return steps.TryGetValue(column, out var row)
                ? [..basis.Select(other => fractions.Of(reduced.Numerators[row][other].Negated(), reduced.Denominator))]
                : [..basis.Select(other => other == column ? ExactFraction.ONE : ExactFraction.ZERO)];
        }
    }

    /// <summary>
    /// The combination of powers which a column stands for, times the denominator.
    /// </summary>
    private ExactPolynomial PolynomialOf(ReducedMatrix combined, int column, int unknown) => Enumerable.Range(0, combined.Rank)
        .Select(exponent => this.arithmetic.Ring.Multiply(combined.Numerators[exponent][column], PowerOf(unknown, exponent)))
        .Aggregate(ExactPolynomial.ZERO, this.arithmetic.Ring.Add);

    private ExactPolynomial Combine(IReadOnlyList<ExactPolynomial> row, ExactMonomial[] monomials, int firstColumn) => Enumerable.Range(firstColumn, monomials.Length - firstColumn)
        .Select(column => this.arithmetic.Ring.Multiply(row[column], ExactPolynomial.Of(new(0, monomials[column]), BigInteger.One)))
        .Aggregate(ExactPolynomial.ZERO, this.arithmetic.Ring.Add);

    private static ExactPolynomial PowerOf(int unknown, int exponent) => exponent == 0 ? ExactPolynomial.ONE : ExactPolynomial.Of(new(0, ExactMonomial.PowerOf(unknown, exponent)), BigInteger.One);

    private IEnumerable<ExactMonomial> MonomialsUpTo(int degree) => unknowns.Aggregate<int, IEnumerable<ExactMonomial>>([ExactMonomial.ONE], (monomials, unknown) => monomials
        .SelectMany(monomial => Enumerable.Range(0, Math.Max(degree - monomial.Degree + 1, 0)).Select(exponent => exponent == 0 ? monomial : monomial.Times(ExactMonomial.PowerOf(unknown, exponent)))));
}