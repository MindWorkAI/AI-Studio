using System.Globalization;

using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Turns the fractions of a computation with matrices into a result somebody can read.
/// </summary>
/// <remarks>
/// The fractions are in lowest terms already, so AngouriMath simplifies only what it knows more about: formulas such as
/// cos(t)^2 + sin(t)^2. It takes a tiny number for 0 while it does, so an entry which has another number such as sin(1) as well keeps
/// its form.<br/><br/>
/// The size of a result is limited before anything of it is checked, since checking takes most of the time.<br/><br/>
/// Make one for each call of a tool, and call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="arithmetic">The arithmetic the fractions belong to.</param>
/// <param name="doubtfulValues">Counts the values of the call which take many digits.</param>
/// <param name="issues">The issues of the result.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class MatrixResultWriter(ExactArithmetic arithmetic, DoubtfulValues doubtfulValues, List<string> issues, CancellationToken token)
{
    private static readonly Entity ZERO = Entity.Number.Integer.Zero;

    private readonly ResultSimplifier simplifier = new(token);

    private readonly ResultDecimals decimals = new(doubtfulValues, issues, token);

    /// <summary>
    /// Writes the entries of a matrix as expressions.
    /// </summary>
    /// <param name="matrix">The matrix.</param>
    /// <returns>The matrix with its expressions.</returns>
    /// <exception cref="MathComputationException">The expressions are too large.</exception>
    public MatrixOperand Write(ExactMatrix matrix)
    {
        RefuseLargeResult(matrix.Entries.Sum(entry => (long)entry.Numerator.Terms.Count + entry.Denominator.Terms.Count));

        var size = 0L;
        var entries = new List<Entity>(matrix.RowCount * matrix.ColumnCount);
        foreach (var entry in matrix.Entries)
        {
            token.ThrowIfCancellationRequested();
            var written = this.WriteEntry(entry);
            size += ExpressionSize.Of(written);
            RefuseLargeResult(size);
            entries.Add(written);
        }

        return new(entries, matrix);
    }

    /// <summary>
    /// Writes a polynomial by the powers of its variable, such as x^2 - (a + d) * x + a * d - b * c.
    /// </summary>
    /// <param name="polynomial">The polynomial, whose denominator does not contain the variable.</param>
    /// <param name="unknown">The position of the variable in the ring.</param>
    /// <returns>The expression.</returns>
    /// <exception cref="MathComputationException">The expression is too large.</exception>
    public Entity WritePolynomial(ExactFraction polynomial, int unknown)
    {
        RefuseLargeResult((long)polynomial.Numerator.Terms.Count + polynomial.Denominator.Terms.Count);

        var size = 0L;
        var terms = new List<WrittenTerm>();
        var coefficients = polynomial.Numerator.CoefficientsOf(unknown);
        for (var exponent = coefficients.Count - 1; exponent >= 0; exponent--)
        {
            token.ThrowIfCancellationRequested();
            var coefficient = arithmetic.Cancellation.Cancel(arithmetic.Fractions.Of(coefficients[exponent], polynomial.Denominator));
            var isNegative = ExactWriter.IsNegativeThroughout(coefficient.Numerator);
            var written = this.WriteEntry(isNegative ? coefficient with { Numerator = coefficient.Numerator.Negated() } : coefficient);
            if (written.Equals(ZERO))
                continue;

            size += ExpressionSize.Of(written);
            RefuseLargeResult(size);
            if (exponent > 0)
            {
                var power = ExactWriter.Write(arithmetic.Ring.Unknowns[unknown], exponent);
                written = written.Equals(Entity.Number.Integer.One) ? power : written * power;
            }

            terms.Add(new(written, isNegative));
        }

        if (terms.Count == 0)
            return ZERO;

        // As in ExactWriter, a negative term does not begin the sum when a positive one can:
        var first = terms.Find(term => !term.IsNegative);
        if (first is null)
            return -terms.Select(term => term.Expression).Aggregate((sum, term) => sum + term);

        return terms.Where(term => term != first).Aggregate(first.Expression, (sum, term) => term.IsNegative ? sum - term.Expression : sum + term.Expression);
    }

    /// <summary>
    /// Looks for a simpler form of a value which formulas are a part of, such as 1 for cos(t)^2 + sin(t)^2.
    /// </summary>
    /// <remarks>
    /// The entries of an inverse get shorter when they are divided by it, and a value which turns out to be a number needs no
    /// condition.
    /// </remarks>
    /// <param name="value">The value.</param>
    /// <returns>The simpler form when there is one which is equal for sure, and otherwise the same value.</returns>
    /// <exception cref="MathComputationException">Nothing decides whether the two are equal.</exception>
    public ExactFraction Simplify(ExactPolynomial value)
    {
        var fraction = ExactFraction.Of(value);
        var written = arithmetic.Writer.Write(value);
        var simplified = this.SimplifyFormulas(fraction, written);
        if (ReferenceEquals(simplified, written))
            return fraction;

        var read = arithmetic.Reader.Read(simplified);
        return arithmetic.ZeroTest.IsZero(arithmetic.Fractions.Subtract(fraction, read).Numerator) ? read : fraction;
    }

    /// <summary>
    /// Writes a result without its decimals, and without anything known about whether it is right.
    /// </summary>
    /// <param name="result">The result. A number is a matrix with a single entry, and a vector one with a single column.</param>
    /// <param name="shape">What the result is.</param>
    /// <param name="nonZeroValues">What must not be 0 for the result to hold. Only values with variables become a part of its condition.</param>
    /// <returns>The result.</returns>
    /// <exception cref="MathComputationException">The result is too long.</exception>
    public LinearAlgebraResult Draft(MatrixOperand result, LinearAlgebraShape shape, IEnumerable<ExactPolynomial> nonZeroValues)
    {
        if (this.simplifier.LeftUnsimplified)
            issues.Add("Parts of the result were computed, but not simplified, since they are too large.");

        string[] texts = [..result.Entries.Select((entry, index) => MathFormatting.ToText(entry, NameOf(shape, result.ColumnCount, index)))];
        var length = texts.Sum(text => (long)text.Length);
        if (length > MathLimits.MAX_MATRIX_RESULT_LENGTH)
            throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"The entries of the result have {length:N0} characters together, but at most {MathLimits.MAX_MATRIX_RESULT_LENGTH:N0} are returned."));

        var text = TextOf(texts, shape, result.ColumnCount);
        var latex = LatexOf([..result.Entries.Select(entry => entry.Latexize())], shape, result.ColumnCount);
        return new(shape, text?.Length > MathLimits.MAX_RESULT_LENGTH ? null : text, latex?.Length > MathLimits.MAX_RESULT_LENGTH ? null : latex, SymbolicVerification.NOT_POSSIBLE)
        {
            Entries = shape is LinearAlgebraShape.NUMBER ? [] : result.Entries,
            ColumnCount = result.ColumnCount,
            Condition = this.ConditionOf(nonZeroValues),
        };
    }

    /// <summary>
    /// Adds the decimals of a result, unless it has variables.
    /// </summary>
    /// <param name="draft">The result as Draft returned it.</param>
    /// <param name="result">The expressions of the result.</param>
    /// <returns>The result with its decimals.</returns>
    public LinearAlgebraResult WithDecimals(LinearAlgebraResult draft, MatrixOperand result)
    {
        if (result.Entries.Any(MathVariables.HasAny))
            return draft;

        var texts = this.decimals.Of(result.Entries, draft.Shape is LinearAlgebraShape.NUMBER ? null : index => PositionOf(draft.Shape, result.ColumnCount, index));
        return draft with { Decimals = texts.Texts, RoundedDecimals = texts.RoundedTexts, Digits = texts.Digits };
    }

    /// <summary>
    /// The decimals of values which are no entries of the result.
    /// </summary>
    /// <param name="values">The values, without variables.</param>
    /// <param name="nameOf">What an issue calls the value at a position, counted from 0.</param>
    /// <returns>The decimals; none at all when too many of the values take many digits, which the issues say.</returns>
    public DecimalTexts DecimalsOf(IReadOnlyList<Entity> values, Func<int, string> nameOf) => this.decimals.Of(values, nameOf);

    /// <summary>
    /// What a text calls an entry of a result.
    /// </summary>
    /// <param name="shape">What the result is.</param>
    /// <param name="columnCount">Its number of columns.</param>
    /// <param name="index">The position of the entry, counted row by row from 0.</param>
    /// <returns>The name, such as Entry 3 of the result.</returns>
    public static string NameOf(LinearAlgebraShape shape, int columnCount, int index) => shape switch
    {
        LinearAlgebraShape.MATRIX => $"The entry in {PositionOf(shape, columnCount, index).ToLowerInvariant()} of the result",
        LinearAlgebraShape.VECTOR => $"{PositionOf(shape, columnCount, index)} of the result",
        _ => "The result",
    };

    private static string PositionOf(LinearAlgebraShape shape, int columnCount, int index) => shape is LinearAlgebraShape.MATRIX
        ? $"Row {index / columnCount + 1}, column {index % columnCount + 1}"
        : $"Entry {index + 1}";

    private Entity WriteEntry(ExactFraction value)
    {
        var written = arithmetic.Writer.Write(value);
        return value.Denominator.Integer is not null && value.Numerator.Terms.Count <= 1 ? written : this.SimplifyFormulas(value, written);
    }

    /// <summary>
    /// Simplifies a value which formulas with variables are a part of.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="written">The value as an expression.</param>
    /// <returns>The simplified expression, or the same one when it is no shorter, or when there is nothing to simplify.</returns>
    private Entity SimplifyFormulas(ExactFraction value, Entity written)
    {
        HashSet<ExactUnknownKind> kinds = [..value.Numerator.Unknowns.Concat(value.Denominator.Unknowns).Select(unknown => arithmetic.Ring.Unknowns[unknown].Kind)];
        if (!kinds.Contains(ExactUnknownKind.FUNCTION) || kinds.Contains(ExactUnknownKind.NUMBER))
            return written;

        var simplified = this.simplifier.Simplify(written);
        return ExpressionSize.Of(simplified) < ExpressionSize.Of(written) ? simplified : written;
    }

    /// <summary>
    /// A single condition for all values which must not be 0: that the product of their different factors is not 0.
    /// </summary>
    /// <param name="nonZeroValues">The values. Only those with variables become a part of the condition.</param>
    /// <returns>The condition, or null when it always holds.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public Entity? ConditionOf(IEnumerable<ExactPolynomial> nonZeroValues)
    {
        var factors = new List<ExactPolynomial>();
        foreach (var value in nonZeroValues.Where(arithmetic.DependsOnVariables))
            foreach (var (factor, _) in arithmetic.Cancellation.FactorsOf(value).Factors.Where(factor => arithmetic.DependsOnVariables(factor.Key)))
            {
                var positive = factor.LeadingCoefficient.Sign < 0 ? factor.Negated() : factor;
                if (!factors.Contains(positive))
                    factors.Add(positive);
            }

        var conditions = this.simplifier.Conditions.Distinct().Select(condition => condition.InnerSimplified).Where(condition => condition is not Entity.Boolean).ToList();
        if (factors.Count > 0)
            conditions.Add(new Entity.Notf(new Entity.Equalsf(factors.Select(arithmetic.Writer.Write).Aggregate((product, factor) => product * factor), ZERO)));

        return conditions.Count == 0 ? null : conditions.Aggregate((all, one) => new Entity.Andf(all, one));
    }

    private static string? TextOf(string[] entries, LinearAlgebraShape shape, int columnCount) => shape switch
    {
        LinearAlgebraShape.MATRIX => MathFormatting.ToListText(entries.Chunk(columnCount).Select(MathFormatting.ToListText)),
        LinearAlgebraShape.VECTOR => MathFormatting.ToListText(entries),
        LinearAlgebraShape.NUMBER => entries[0],
        _ => null,
    };

    private static string? LatexOf(string[] entries, LinearAlgebraShape shape, int columnCount) => shape switch
    {
        LinearAlgebraShape.MATRIX or LinearAlgebraShape.VECTOR => MathFormatting.ToMatrixLatex(entries.Chunk(columnCount)),
        LinearAlgebraShape.NUMBER => entries[0],
        _ => null,
    };

    private static void RefuseLargeResult(long size)
    {
        if (size > MathLimits.MAX_MATRIX_RESULT_SIZE)
            throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"The exact result has more than {MathLimits.MAX_MATRIX_RESULT_SIZE:N0} numbers, variables, and operations, which is the limit of the tool. The entries grow with the size of the matrix, and with the number of different variables and roots in it."));
    }
}