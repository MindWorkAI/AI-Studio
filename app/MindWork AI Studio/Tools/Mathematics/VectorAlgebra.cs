using System.Globalization;

using AngouriMath;
using AngouriMath.Core;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Computes with vectors exactly, checks each result, and gives its decimals.
/// </summary>
/// <remarks>
/// It builds every result from its definition, such as the sum of the products for a dot product, and lets AngouriMath
/// simplify it. The operations AngouriMath has itself are not used: they answer vectors which do not fit with the
/// unevaluated operation, see AngouriMathVectorBehaviorTests.<br/><br/>
/// The size of an expression bounds the work, never the time, see MathLimits: a result which is too large is refused
/// before anything is simplified, and only so much of a result with variables is simplified as fits into a budget. The
/// rest is computed, but keeps its form, and the issues say so.<br/><br/>
/// The checks begin with the property which defines the result, such as the right angles of a cross product, since
/// SymbolicResultCheck proves less and less the more it was asked. Then every part is compared with its form before it
/// was simplified. A result without variables is checked numerically at least.<br/><br/>
/// The entries come from VectorEntryReader, and the caller makes sure that the vectors fit the operation. An operation
/// with a length or a dot product takes real entries only. Make one for each call of a tool, and call it inside a
/// computation of MathComputationService.
/// </remarks>
/// <param name="domain">Whether the variables stand for real or for complex numbers. Complex ones are needed as soon as an entry is not real.</param>
/// <param name="issues">The issues of the result.</param>
/// <param name="logger">Hears about proofs which contradict the values of the expressions.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class VectorAlgebra(Domain domain, List<string> issues, ILogger logger, CancellationToken token)
{
    /// <summary>
    /// How many significant digits a decimal has: as many as a double, since the numeric methods for matrices carry no more either.
    /// </summary>
    public const int DIGITS = 15;

    /// <summary>
    /// The precision at which two forms of an angle are compared.
    /// </summary>
    private const int COMPARED_PRECISION = 100;

    /// <summary>
    /// How many digits of two forms of an angle have to agree. The arccos of a number close to 1 loses many of its own.
    /// </summary>
    private const int COMPARED_DIGITS = 30;

    private static readonly Entity ZERO = Entity.Number.Integer.Zero;

    private static readonly Entity ONE = Entity.Number.Integer.One;

    private readonly SymbolicResultCheck check = new(domain, issues, logger);

    private readonly List<Entity> conditions = [];

    private readonly List<Entity> partsOtherThanZero = [];

    private readonly List<SimplifiedFactor> factors = [];

    private long remainingSimplificationSize = MathLimits.MAX_VECTOR_SIMPLIFICATION_TOTAL;

    private long remainingNumberSimplificationSize = MathLimits.MAX_VECTOR_NUMBER_SIMPLIFICATION_TOTAL;

    private bool leftUnsimplified;

    /// <summary>
    /// Adds vectors of the same length.
    /// </summary>
    /// <param name="vectors">The vectors.</param>
    /// <returns>The sum.</returns>
    public VectorResult Add(IReadOnlyList<IReadOnlyList<Entity>> vectors) => this.VectorOf([..Enumerable.Range(0, vectors[0].Count).Select(index => vectors.Select(vector => vector[index]).Aggregate((sum, entry) => sum + entry))]);

    /// <summary>
    /// Subtracts one vector from another one of the same length.
    /// </summary>
    /// <param name="first">The vector to subtract from.</param>
    /// <param name="second">The vector which is subtracted.</param>
    /// <returns>The difference.</returns>
    public VectorResult Subtract(IReadOnlyList<Entity> first, IReadOnlyList<Entity> second) => this.VectorOf(DifferenceOf(first, second));

    /// <summary>
    /// Adds up multiples of vectors of the same length.
    /// </summary>
    /// <param name="coefficients">One coefficient for each vector.</param>
    /// <param name="vectors">The vectors; a single one is scaled.</param>
    /// <returns>The linear combination.</returns>
    public VectorResult Combine(IReadOnlyList<Entity> coefficients, IReadOnlyList<IReadOnlyList<Entity>> vectors) => this.VectorOf([..Enumerable.Range(0, vectors[0].Count).Select(index => vectors.Select((vector, number) => coefficients[number] * vector[index]).Aggregate((sum, product) => sum + product))]);

    /// <summary>
    /// Multiplies two vectors of the same length to a number.
    /// </summary>
    /// <param name="first">One vector.</param>
    /// <param name="second">The other vector.</param>
    /// <returns>The dot product.</returns>
    public VectorResult Dot(IReadOnlyList<Entity> first, IReadOnlyList<Entity> second) => this.NumberOf(DotOf(first, second));

    /// <summary>
    /// Multiplies two vectors with three entries to a vector perpendicular to both.
    /// </summary>
    /// <param name="first">One vector.</param>
    /// <param name="second">The other vector.</param>
    /// <returns>The cross product.</returns>
    public VectorResult Cross(IReadOnlyList<Entity> first, IReadOnlyList<Entity> second)
    {
        Entity[] raw =
        [
            first[1] * second[2] - first[2] * second[1],
            first[2] * second[0] - first[0] * second[2],
            first[0] * second[1] - first[1] * second[0],
        ];

        return this.VectorOf(raw, result => SymbolicResultCheck.Combined(
            this.check.Holds(DotOf(result, first), ZERO, "The right angle between the result and vector 1", "their dot product", "the expected value"),
            this.check.Holds(DotOf(result, second), ZERO, "The right angle between the result and vector 2", "their dot product", "the expected value")));
    }

    /// <summary>
    /// The length of a vector.
    /// </summary>
    /// <param name="vector">The vector.</param>
    /// <param name="norm">How the length is measured.</param>
    /// <returns>The length.</returns>
    public VectorResult Norm(IReadOnlyList<Entity> vector, VectorNorm norm) => norm switch
    {
        VectorNorm.MANHATTAN => this.NumberOf(SumOf(vector.Select(AbsoluteValueOf))),
        VectorNorm.MAXIMUM => this.MaximumOf([..vector.Select(AbsoluteValueOf)]),
        _ => this.NumberOf(LengthOf(this.SquareOf(vector))),
    };

    /// <summary>
    /// The distance between two vectors of the same length, i.e., the length of their difference.
    /// </summary>
    /// <param name="first">One vector.</param>
    /// <param name="second">The other vector.</param>
    /// <param name="norm">How the length is measured.</param>
    /// <returns>The distance.</returns>
    public VectorResult Distance(IReadOnlyList<Entity> first, IReadOnlyList<Entity> second, VectorNorm norm) => this.Norm(DifferenceOf(first, second), norm);

    /// <summary>
    /// The vector of length 1 with the same direction.
    /// </summary>
    /// <param name="vector">The vector.</param>
    /// <returns>The normalized vector.</returns>
    /// <exception cref="MathComputationException">Every entry of the vector is 0.</exception>
    public VectorResult Normalize(IReadOnlyList<Entity> vector)
    {
        RefuseZeroVector(vector, "vector 1", "a zero vector has no direction");
        var square = this.SquareOf(vector);
        var length = LengthOf(square);
        this.ExcludeZeroVector(vector, square, length);
        return this.VectorOf([..vector.Select(entry => entry / length)], result => this.check.Holds(DotOf(result, result), ONE, "The length 1 of the result", "the dot product of the result with itself", "the expected value"));
    }

    /// <summary>
    /// The part of a vector in the direction of another one.
    /// </summary>
    /// <param name="first">The vector which is projected.</param>
    /// <param name="second">The vector it is projected onto.</param>
    /// <returns>The projection.</returns>
    /// <exception cref="MathComputationException">Every entry of the second vector is 0.</exception>
    public VectorResult Project(IReadOnlyList<Entity> first, IReadOnlyList<Entity> second)
    {
        RefuseZeroVector(second, "vector 2", "nothing can be projected onto a zero vector");
        var square = this.SquareOf(second);
        this.ExcludeZeroVector(second, square);
        var product = DotOf(first, second);
        var scale = this.Factor(this.Factor(product) / square);
        return this.VectorOf([..second.Select(entry => scale * entry)], result => this.check.Holds(DotOf(result, second), product, "The projection", "the dot product of the result and vector 2", "that of vector 1 and vector 2"));
    }

    /// <summary>
    /// The angle between two vectors of the same length, from 0 to pi.
    /// </summary>
    /// <remarks>
    /// AngouriMath takes a tiny angle for 0, and a decimal from the arccos of a number close to 1 loses half of its
    /// digits. For numbers, |a|^2 * |b|^2 - (a·b)^2 therefore decides first whether the vectors are parallel, and the
    /// decimal comes from the arctan of its root. A nicer form counts only when it equals that one.
    /// </remarks>
    /// <param name="first">One vector.</param>
    /// <param name="second">The other vector.</param>
    /// <returns>The angle in radians, and in degrees when it has decimals.</returns>
    /// <exception cref="MathComputationException">Every entry of one of the vectors is 0.</exception>
    public VectorResult Angle(IReadOnlyList<Entity> first, IReadOnlyList<Entity> second)
    {
        RefuseZeroVector(first, "vector 1", "a zero vector has no direction");
        RefuseZeroVector(second, "vector 2", "a zero vector has no direction");

        var rawFirstSquare = DotOf(first, first);
        var rawSecondSquare = DotOf(second, second);
        var rawProduct = DotOf(first, second);
        var rawCosine = rawProduct / (MathS.Sqrt(rawFirstSquare) * MathS.Sqrt(rawSecondSquare));
        RefuseLargeResult([rawCosine]);

        var firstSquare = this.SquareOf(first);
        var secondSquare = this.SquareOf(second);
        var product = this.Simplify(rawProduct);
        var lengths = LengthOf(firstSquare) * LengthOf(secondSquare);
        this.ExcludeZeroVector(first, firstSquare, lengths);
        this.ExcludeZeroVector(second, secondSquare, lengths);
        var cosine = this.Simplify(product / lengths);
        var arccos = MathS.Arccos(cosine);
        if (MathVariables.HasAny(rawCosine))
        {
            var isCosine = this.IsSimplified(rawCosine, cosine, "The cosine of the angle", "cosine");
            return MathVariables.HasAny(cosine)
                ? this.Written(arccos, isCosine)
                : this.AngleOf(this.MultipleOfPi(arccos) is { } multiple && IsSameAngle(multiple, arccos) ? multiple : arccos, isCosine, arccos);
        }

        var sign = NumericEvaluator.SignOf(product);
        var difference = firstSquare * secondSquare - MathS.Pow(product, 2);
        if (NumericEvaluator.SignOf(difference) == 0)
        {
            Entity parallel = sign < 0 ? MathS.pi : ZERO;
            return this.AngleOf(parallel, this.check.Holds(rawFirstSquare * rawSecondSquare, MathS.Pow(rawProduct, 2), "That both vectors are parallel", "the product of their squared lengths", "the square of their dot product"), parallel);
        }

        var quotient = MathS.Arctan(LengthOf(difference) / product);
        Entity angle = sign switch
        {
            0 => MathS.pi / 2,
            > 0 => quotient,
            _ => MathS.pi + quotient,
        };

        // AngouriMath takes a tiny angle for 0, which this one is not:
        if (this.MultipleOfPi(arccos) is { } multipleOfPi && !multipleOfPi.Equals(ZERO) && IsSameAngle(multipleOfPi, angle))
            return this.AngleOf(multipleOfPi, SymbolicVerification.PASSED, angle);

        return IsSameAngle(arccos, angle)
            ? this.AngleOf(arccos, this.IsSimplified(rawCosine, cosine, "The cosine of the angle", "cosine"), angle)
            : this.AngleOf(angle, SymbolicVerification.PASSED, angle);
    }

    /// <summary>
    /// An angle as AngouriMath simplifies it when that needs no inverse function anymore, such as pi / 3; otherwise null.
    /// </summary>
    private Entity? MultipleOfPi(Entity arccos) => this.Simplify(arccos) is var simplified && HasInverseFunction(simplified) ? null : simplified;

    /// <summary>
    /// Whether two forms of an angle have the same value, to far more digits than are shown.
    /// </summary>
    private static bool IsSameAngle(Entity form, Entity angle) => MathFormatting.CountMatchingDigits(NumericEvaluator.EvaluateAt(form, COMPARED_PRECISION), NumericEvaluator.EvaluateAt(angle, COMPARED_PRECISION), COMPARED_DIGITS) >= COMPARED_DIGITS;

    /// <summary>
    /// Writes an angle with its decimals.
    /// </summary>
    /// <param name="exact">The exact form.</param>
    /// <param name="verification">What the check found.</param>
    /// <param name="number">The form which the decimals come from.</param>
    private VectorResult AngleOf(Entity exact, SymbolicVerification verification, Entity number)
    {
        var result = this.Written(exact, verification);
        var value = NumericEvaluator.Evaluate(number, DIGITS, token);
        if (value.Digits == 0)
        {
            issues.Add("The angle is not 0, but too small for the tool to give a decimal.");
            return result;
        }

        // The value has more digits than are shown, so the degrees keep as many certain ones as the radians:
        var context = EContext.ForPrecision(2 * DIGITS);
        var degrees = value.Value.RealPart.EDecimal.Multiply(180, context).Divide(EDecimal.PI(context), context);
        issues.AddRange(value.Issues);
        return result with
        {
            Decimals = [MathFormatting.FormatNumber(value.Value, value.Digits)],
            Digits = value.Digits,
            Degrees = MathFormatting.FormatDecimal(degrees, value.Digits),
            ExactDegrees = HasInverseFunction(exact) ? null : (exact * 180 / MathS.pi).Simplify() as Entity.Number.Rational,
        };
    }

    private static bool HasInverseFunction(Entity expression) => expression.Nodes.Any(node => node is Entity.Arccosf or Entity.Arcsinf or Entity.Arctanf or Entity.Arccotanf or Entity.Arcsecantf or Entity.Arccosecantf);

    /// <summary>
    /// The largest of several expressions which are not negative.
    /// </summary>
    /// <remarks>
    /// AngouriMath leaves the maximum of two roots open, see AngouriMathVectorBehaviorTests, so their decimals decide.
    /// With variables, the maximum of all of them is the answer.
    /// </remarks>
    private VectorResult MaximumOf(IReadOnlyList<Entity> values)
    {
        RefuseLargeResult(values);
        Entity[] numbers = [..values.Where(value => !MathVariables.HasAny(value))];
        Entity[] largest = numbers.Length == 0 ? [] : [numbers.Aggregate((one, other) => NumericEvaluator.SignOf(other - one) > 0 ? other : one)];
        var raw = values.Where(MathVariables.HasAny).Distinct().Concat(largest).Aggregate((one, other) => new Entity.Maxf(one, other));
        return this.NumberOf(raw, numbers.All(NumericEvaluator.IsExactArithmetic) ? SymbolicVerification.PROVED : SymbolicVerification.PASSED);
    }

    /// <summary>
    /// Simplifies and checks a single expression.
    /// </summary>
    /// <param name="raw">The expression as the definition gives it.</param>
    /// <param name="verification">How far the way to that expression was checked.</param>
    private VectorResult NumberOf(Entity raw, SymbolicVerification verification = SymbolicVerification.PROVED)
    {
        RefuseLargeResult([raw]);
        var result = this.Simplify(raw);
        var written = this.Written(result, verification);
        verification = SymbolicResultCheck.Combined(verification, this.IsEveryFactorRight());
        if (verification is not SymbolicVerification.FAILED)
            verification = SymbolicResultCheck.Combined(verification, this.IsSimplified(raw, result, "The result", "result"));

        return this.WithDecimals(written with { Verification = verification }, [result]);
    }

    /// <summary>
    /// Simplifies and checks the entries of a vector.
    /// </summary>
    /// <param name="raw">The entries as the definition gives them.</param>
    /// <param name="property">Checks the property which defines the result, or null when the entries are the definition.</param>
    private VectorResult VectorOf(IReadOnlyList<Entity> raw, Func<IReadOnlyList<Entity>, SymbolicVerification>? property = null)
    {
        RefuseLargeResult(raw);
        Entity[] result = [..raw.Select(this.Simplify)];
        var written = this.Written(MathS.Vector(result), SymbolicVerification.PROVED);
        var verification = property?.Invoke(result) ?? SymbolicVerification.PROVED;
        if (verification is not SymbolicVerification.FAILED)
            verification = SymbolicResultCheck.Combined(verification, this.IsEveryFactorRight());

        // One wrong entry settles it, and more of them would only repeat the issue:
        for (var index = 0; index < result.Length && verification is not SymbolicVerification.FAILED; index++)
        {
            token.ThrowIfCancellationRequested();
            verification = SymbolicResultCheck.Combined(verification, this.IsSimplified(raw[index], result[index], $"Entry {index + 1} of the result", "entry"));
        }

        return this.WithDecimals(written with { Verification = verification, Entries = result }, result);
    }

    private SymbolicVerification IsEveryFactorRight()
    {
        var verification = SymbolicVerification.PROVED;
        foreach (var factor in this.factors)
            verification = SymbolicResultCheck.Combined(verification, this.IsSimplified(factor.Raw, factor.Simplified, "A factor of the result", "factor"));

        return verification;
    }

    private SymbolicVerification IsSimplified(Entity raw, Entity simplified, string subject, string noun) => this.check.Holds(raw, simplified, subject, $"the {noun} before simplifying it", $"the simplified {noun}");

    /// <summary>
    /// Writes a result, whose length is thereby checked before anything is proved about it.
    /// </summary>
    private VectorResult Written(Entity value, SymbolicVerification verification)
    {
        if (this.leftUnsimplified)
            issues.Add("Parts of the result were computed, but not simplified, since they are too large.");

        var condition = this.conditions.Distinct().Where(condition => !this.IsExcluded(condition)).Aggregate((Entity?)null, (all, one) => all is null ? one : new Entity.Andf(all, one))?.InnerSimplified;
        return new(value, MathFormatting.ToText(value, "The result"), MathFormatting.ToLatex(value, "The LaTeX of the result"), verification) { Condition = condition is null or Entity.Boolean ? null : condition };
    }

    private VectorResult WithDecimals(VectorResult result, IReadOnlyList<Entity> values)
    {
        if (values.Any(MathVariables.HasAny))
            return result;

        var decimals = this.DecimalsOf(values);
        return result with { Decimals = decimals.Texts, RoundedDecimals = decimals.RoundedTexts, Digits = decimals.Digits };
    }

    private DecimalTexts DecimalsOf(IReadOnlyList<Entity> values)
    {
        var texts = new List<string>(values.Count);
        var roundedTexts = new List<string>(values.Count);
        var digits = DIGITS;
        foreach (var value in values)
        {
            var number = NumericEvaluator.Evaluate(value, DIGITS, token);
            texts.Add(MathFormatting.FormatNumber(number.Value, Math.Max(number.Digits, 1)));
            roundedTexts.Add(MathFormatting.FormatNumber(number.Value, Math.Clamp(number.Digits, 1, MathLimits.ROUNDED_DIGITS)));
            digits = Math.Min(digits, number.Digits);
            issues.AddRange(number.Issues.Select(issue => values.Count == 1 ? issue : $"Entry {texts.Count}: {issue}"));
        }

        return new(texts, roundedTexts, digits);
    }

    /// <summary>
    /// Simplifies an expression as far as the budget of the call allows, and keeps its condition apart.
    /// </summary>
    /// <remarks>
    /// While AngouriMath simplifies, it takes a tiny number for 0, so the quotient of two of them has no value anymore,
    /// as in 10^(-400) / sqrt(10^(-800)). Such an expression keeps its form.
    /// </remarks>
    private Entity Simplify(Entity expression)
    {
        token.ThrowIfCancellationRequested();
        var simplified = NumericEvaluator.IsExactArithmetic(expression) ? expression.InnerSimplified : this.SimplifiedWithinBudget(expression);
        while (simplified is Entity.Providedf provided)
        {
            this.conditions.Add(provided.Predicate);
            simplified = provided.Expression;
        }

        return simplified is Entity.Number.Complex number && !(number.RealPart.EDecimal.IsFinite && number.ImaginaryPart.EDecimal.IsFinite) ? expression : simplified;
    }

    /// <summary>
    /// Simplifies an expression when it still fits into the budget, or else its terms, one by one.
    /// </summary>
    /// <remarks>
    /// The terms of a long sum are what brings its roots together: from the squared length of a hundred roots, each term
    /// becomes a whole number.
    /// </remarks>
    private Entity SimplifiedWithinBudget(Entity expression)
    {
        if (this.IsWithinBudget(expression))
            return expression.Simplify();

        if (expression is Entity.Sumf && !MathVariables.HasAny(expression))
            return SumOf(TermsOf(expression).Select(term => this.IsWithinBudget(term) ? term.Simplify() : term)).InnerSimplified;

        this.leftUnsimplified = true;
        return expression.InnerSimplified;
    }

    /// <summary>
    /// Whether an expression still fits into the budget, which it then uses up in part. Without variables, simplifying takes far less.
    /// </summary>
    private bool IsWithinBudget(Entity expression)
    {
        var size = Math.Max(ExpressionSize.Of(expression), MathLimits.MIN_VECTOR_SIMPLIFICATION_SIZE);
        if (!MathVariables.HasAny(expression))
            return TryUse(ref this.remainingNumberSimplificationSize, size, MathLimits.MAX_VECTOR_NUMBER_SIMPLIFICATION_SIZE);

        return TryUse(ref this.remainingSimplificationSize, size, MathLimits.MAX_VECTOR_SIMPLIFICATION_SIZE);
    }

    private static bool TryUse(ref long remaining, long size, int maximum)
    {
        if (size > maximum || size > remaining)
            return false;

        remaining -= size;
        return true;
    }

    /// <summary>
    /// The terms of a sum, in their order.
    /// </summary>
    private static List<Entity> TermsOf(Entity sum)
    {
        var terms = new List<Entity>();
        while (sum is Entity.Sumf(var others, var last))
        {
            terms.Add(last);
            sum = others;
        }

        terms.Add(sum);
        terms.Reverse();
        return terms;
    }

    /// <summary>
    /// Simplifies a part which every entry of the result contains, and remembers to check it.
    /// </summary>
    private Entity Factor(Entity raw)
    {
        RefuseLargeResult([raw]);
        var simplified = this.Simplify(raw);
        this.factors.Add(new(raw, simplified));
        return simplified;
    }

    /// <summary>
    /// The squared length of a vector.
    /// </summary>
    /// <remarks>
    /// AngouriMath takes that of a tiny vector, such as (exp(-3000), 0), for 0 and would then divide by it.
    /// </remarks>
    private Entity SquareOf(IReadOnlyList<Entity> vector)
    {
        var raw = DotOf(vector, vector);
        var square = this.Factor(raw);
        if (!square.Equals(ZERO) || vector.All(IsZero))
            return square;

        this.factors.RemoveAt(this.factors.Count - 1);
        return raw;
    }

    /// <summary>
    /// The length which belongs to a squared length, as a rational number when it is one.
    /// </summary>
    /// <remarks>
    /// A rational length leaves nothing but arithmetic with rational numbers, which is proved exactly.
    /// </remarks>
    private static Entity LengthOf(Entity square)
    {
        if (!NumericEvaluator.IsExactArithmetic(square) || square.InnerSimplified is not Entity.Number.Rational rational)
            return MathS.Sqrt(square);

        // The root of n / d is that of n * d, divided by d. That way, the fraction need not be in lowest terms, and
        // finding those takes minutes for a denominator such as 10^1200:
        var denominator = rational.ERational.Denominator;
        var product = rational.ERational.Numerator * denominator;
        var root = product.Sqrt();
        return (root * root).Equals(product) ? Entity.Number.Rational.Create(ERational.Create(root, denominator)) : MathS.Sqrt(rational);
    }

    /// <summary>
    /// Adds the condition that a vector is not 0, unless one of its entries is a number other than 0.
    /// </summary>
    /// <param name="vector">The vector.</param>
    /// <param name="parts">What is not 0 either then, so that no condition repeats it in another form.</param>
    private void ExcludeZeroVector(IReadOnlyList<Entity> vector, params ReadOnlySpan<Entity> parts)
    {
        this.partsOtherThanZero.AddRange(parts);
        Entity[] unknown = [..vector.Where(MathVariables.HasAny)];
        if (unknown.Length == 0 || vector.Any(entry => !MathVariables.HasAny(entry) && !IsZero(entry)))
            return;

        this.conditions.Add(new Entity.Notf(unknown.Select(Entity (entry) => new Entity.Equalsf(entry, ZERO)).Aggregate((all, one) => new Entity.Andf(all, one))));
    }

    /// <summary>
    /// Whether a condition only says that a part is not 0, which is excluded in another form already.
    /// </summary>
    private bool IsExcluded(Entity condition) => condition is Entity.Notf(Entity.Equalsf(var part, var zero)) && zero.Equals(ZERO) && this.partsOtherThanZero.Contains(part);

    /// <summary>
    /// The absolute value of a real entry, which is the entry itself or its opposite when its sign is known.
    /// </summary>
    private static Entity AbsoluteValueOf(Entity entry)
    {
        if (MathVariables.HasAny(entry))
            return MathS.Abs(entry);

        return NumericEvaluator.SignOf(entry) < 0 ? -entry : entry;
    }

    private static void RefuseZeroVector(IReadOnlyList<Entity> vector, string name, string reason)
    {
        if (vector.All(IsZero))
            throw new MathComputationException($"Every entry of {name} evaluates to 0, but {reason}.");
    }

    /// <summary>
    /// Whether an entry is 0, whatever its variables stand for.
    /// </summary>
    private static bool IsZero(Entity entry) => MathVariables.HasAny(entry)
        ? RationalIdentity.Decide(entry, ZERO).Verdict is IdentityVerdict.PROVED
        : NumericEvaluator.SignOf(entry) == 0;

    private static void RefuseLargeResult(IReadOnlyList<Entity> raw)
    {
        var size = raw.Sum(ExpressionSize.Of);
        if (size > MathLimits.MAX_VECTOR_RESULT_SIZE)
            throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"The result would have {size:N0} numbers, variables, and operations before it is simplified, but at most {MathLimits.MAX_VECTOR_RESULT_SIZE:N0} are computed exactly."));

        foreach (var expression in raw)
            MathGuards.CheckExactSize(expression);
    }

    private static Entity[] DifferenceOf(IReadOnlyList<Entity> first, IReadOnlyList<Entity> second) => [..first.Zip(second, (one, other) => one - other)];

    private static Entity DotOf(IReadOnlyList<Entity> first, IReadOnlyList<Entity> second) => SumOf(first.Zip(second, (one, other) => one * other));

    private static Entity SumOf(IEnumerable<Entity> terms) => terms.Aggregate((sum, term) => sum + term);

    /// <summary>
    /// A part which every entry of the result contains, before and after it was simplified.
    /// </summary>
    private sealed record SimplifiedFactor(Entity Raw, Entity Simplified);

    /// <summary>
    /// The decimals of a result, the same ones rounded, and how many digits each of the first ones has for certain.
    /// </summary>
    private sealed record DecimalTexts(IReadOnlyList<string> Texts, IReadOnlyList<string> RoundedTexts, int Digits);
}